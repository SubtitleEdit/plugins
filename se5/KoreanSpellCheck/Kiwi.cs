using System.Runtime.InteropServices;

namespace SubtitleEdit.Plugins.KoreanSpellCheck;

internal sealed class Kiwi : IDisposable
{
    // Version-dependent model hashes and native ABI must also be checked on update.
    internal const string Version = "0.25.0";
    internal const string LibraryVariable = "KOREAN_SPELL_CHECK_KIWI_LIBRARY";
    internal const string ModelVariable = "KOREAN_SPELL_CHECK_KIWI_MODEL";
    private const int BuildDefaultWithCong = 15 | 0x0400;
    private const int MatchAll = 0x3f | (1 << 23);
    private const int BasicTypoSet = 1;
    private const float FuzzyTypoCost = 2.0f;

    private static UiStrings _resolverStrings = UiStrings.For(null);
    private readonly UiStrings _strings;
    private nint _handle;
    private nint _typos;
    private nint _basicTypos;

    static Kiwi()
    {
        NativeLibrary.SetDllImportResolver(typeof(Kiwi).Assembly, (name, _, _) =>
        {
            if (name != Native.Library)
            {
                return 0;
            }

            var libraryName = OperatingSystem.IsMacOS() ? "libkiwi.dylib" :
                OperatingSystem.IsWindows() ? "kiwi.dll" : "libkiwi.so";
            var path = GetAssetPath(LibraryVariable, libraryName);
            if (!File.Exists(path))
            {
                throw new FileNotFoundException(
                    _resolverStrings.Format(_resolverStrings.MissingLibraryFormat, Version, LibraryVariable), path);
            }

            return NativeLibrary.Load(path);
        });
    }

    internal Kiwi(UiStrings strings)
    {
        _strings = strings;
        _resolverStrings = strings;

        if (!KiwiAssets.IsSupportedPlatform)
        {
            throw new NotSupportedException(_strings.UnsupportedPlatform);
        }

        var model = GetAssetPath(ModelVariable, KiwiAssets.ModelDirectory);
        KiwiAssets.ValidateModel(model, _strings);

        var version = Marshal.PtrToStringUTF8(Native.kiwi_version());
        if (version != Version)
        {
            throw new InvalidDataException(_strings.Format(_strings.LibraryVersionMismatchFormat, Version, version ?? string.Empty));
        }

        _handle = RequireHandle(Native.kiwi_init(model, 1, BuildDefaultWithCong, 0));
        try
        {
            // The basic set excludes continual and lengthening corrections.
            var basic = RequireHandle(Native.kiwi_typo_get_default(BasicTypoSet));
            _basicTypos = RequireHandle(Native.kiwi_typo_prepare(basic));
            var typoSet = RequireHandle(Native.kiwi_typo_copy(basic));
            try
            {
                if (Native.kiwi_typo_set_fuzzy_typo_cost(typoSet, FuzzyTypoCost, 0, 3) < 0)
                    throw NativeError();
                _typos = RequireHandle(Native.kiwi_typo_prepare(typoSet));
            }
            finally
            {
                Native.kiwi_typo_close(typoSet);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal bool IsDictionaryNoun(string form)
    {
        var count = Native.kiwi_find_morphemes(_handle, form, "NNG", -1, out _, 1);
        return count < 0 ? throw NativeError() : count > 0;
    }

    internal string Space(string text)
    {
        var result = RequireHandle(Native.kiwi_space(_handle, text, 0));
        try
        {
            return Marshal.PtrToStringUTF8(result)!;
        }
        finally
        {
            Native.kiwi_free_string(result);
        }
    }

    internal List<Morpheme> Analyze(string text, bool fuzzy = true)
        => AnalyzeAlternatives(text, 1, fuzzy)[0].Tokens;

    internal List<AnalysisResult> AnalyzeAlternatives(string text, int topN, bool fuzzy = true)
    {
        var options = new AnalyzeOptions
        {
            MatchOptions = MatchAll,
            DialectCost = 3,
            TypoTransformer = fuzzy ? _typos : _basicTypos,
            TypoThreshold = 2.5f,
        };

        // The wide API returns UTF-16 ranges, matching offsets in .NET strings.
        var result = RequireHandle(Native.kiwi_analyze_w(_handle, text, topN, options, 0));
        try
        {
            var size = Native.kiwi_res_size(result);
            if (size <= 0)
            {
                throw NativeError();
            }

            var analyses = new List<AnalysisResult>(size);
            for (var analysis = 0; analysis < size; analysis++)
            {
                var count = Native.kiwi_res_word_num(result, analysis);
                if (count < 0) throw NativeError();
                var tokens = new List<Morpheme>(count);
                for (var index = 0; index < count; index++)
                {
                    tokens.Add(new Morpheme(
                        Native.kiwi_res_position(result, analysis, index),
                        Native.kiwi_res_length(result, analysis, index),
                        Marshal.PtrToStringUni(RequireHandle(Native.kiwi_res_form_w(result, analysis, index)))!,
                        Marshal.PtrToStringUTF8(RequireHandle(Native.kiwi_res_tag(result, analysis, index)))!,
                        Native.kiwi_res_typo_cost(result, analysis, index)));
                }
                analyses.Add(new AnalysisResult(Native.kiwi_res_prob(result, analysis), tokens));
            }
            return analyses;
        }
        finally
        {
            Native.kiwi_res_close(result);
        }
    }

    public void Dispose()
    {
        if (_basicTypos != 0)
        {
            Native.kiwi_prepared_typo_close(_basicTypos);
            _basicTypos = 0;
        }

        if (_typos != 0)
        {
            Native.kiwi_prepared_typo_close(_typos);
            _typos = 0;
        }

        if (_handle != 0)
        {
            Native.kiwi_close(_handle);
            _handle = 0;
        }
    }

    private static string GetAssetPath(string variable, string relativePath) =>
        Path.GetFullPath(Environment.GetEnvironmentVariable(variable) is { Length: > 0 } path
            ? path : Path.Combine(KiwiAssets.DefaultDirectory, relativePath));

    private nint RequireHandle(nint handle) => handle != 0 ? handle : throw NativeError();

    private InvalidOperationException NativeError() =>
        new(_strings.Format(
            _strings.NativeErrorFormat,
            Marshal.PtrToStringUTF8(Native.kiwi_error()) ?? _strings.UnknownNativeError));

    // kiwi_analyze_option_t is passed by value. Keep the Kiwi C API field order and native alignment.
    [StructLayout(LayoutKind.Sequential)]
    private struct AnalyzeOptions
    {
        public int MatchOptions;
        public nint Blocklist;
        public int OpenEnding;
        public int AllowedDialects;
        public float DialectCost;
        public nint TypoTransformer;
        public float TypoThreshold;
    }

    private static class Native
    {
        public const string Library = "KoreanSpellCheck.Kiwi";

        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)]
        internal static extern int kiwi_find_morphemes(nint handle, [MarshalAs(UnmanagedType.LPUTF8Str)] string form,
            [MarshalAs(UnmanagedType.LPStr)] string tag, int senseId, out uint morphId, int maxCount);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern nint kiwi_version();
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern nint kiwi_error();
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern nint kiwi_init([MarshalAs(UnmanagedType.LPUTF8Str)] string modelPath, int threads, int options, int dialects);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern nint kiwi_typo_get_default(int set);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern nint kiwi_typo_copy(nint typos);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int kiwi_typo_set_fuzzy_typo_cost(nint typos, float cost, int realWordErrors, int minJamo);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int kiwi_typo_close(nint typos);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern nint kiwi_typo_prepare(nint typos);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int kiwi_prepared_typo_close(nint typos);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int kiwi_close(nint handle);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern nint kiwi_space(nint handle, [MarshalAs(UnmanagedType.LPUTF8Str)] string text, int resetWhitespace);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int kiwi_free_string(nint value);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern nint kiwi_analyze_w(nint handle, [MarshalAs(UnmanagedType.LPWStr)] string text, int topN, AnalyzeOptions options, nint pretokenized);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int kiwi_res_word_num(nint result, int analysis);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int kiwi_res_size(nint result);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern float kiwi_res_prob(nint result, int analysis);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int kiwi_res_position(nint result, int analysis, int token);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int kiwi_res_length(nint result, int analysis, int token);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern nint kiwi_res_form_w(nint result, int analysis, int token);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern nint kiwi_res_tag(nint result, int analysis, int token);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern float kiwi_res_typo_cost(nint result, int analysis, int token);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int kiwi_res_close(nint result);
    }
}

internal sealed record Morpheme(int Start, int Length, string Form, string Tag, float TypoCost)
{
    internal int End => Start + Length;
}

internal sealed record AnalysisResult(float Score, List<Morpheme> Tokens);
