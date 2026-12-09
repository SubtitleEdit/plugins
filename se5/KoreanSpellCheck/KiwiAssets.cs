using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace SubtitleEdit.Plugins.KoreanSpellCheck;

internal static class KiwiAssets
{
    internal static string ModelDirectory => Path.Combine("models", "cong", "base");

    internal static readonly (string Name, string Hash)[] ModelFiles =
    [
        ("combiningRule.txt", "B86B2AC68B570345CAA7C583A928A03D449A6C985D2F23C5DDE611DE978DD424"),
        ("cong.mdl", "5F64105E45F04E5313F41C0FF1DB5FE629780C8076C4A6FD3B1B2CF78C2CC934"),
        ("default.dict", "A9DDDF06A6E45CDEA7B76839CA3D7ECFE25682DA6240BD17E586CC3CC85129B6"),
        ("dialect.dict", "BB6F0AB37DBFCC0FD33DC679121218D24725AE438F31BB362F9B24703E93CDA2"),
        ("extract.mdl", "A0C92FFC051E43AE497845CDB8D4C8B9E2F359893CB55C67279C76D1D531EE17"),
        ("multi.dict", "E9EFF7712D163B214C750333A5D388AB77B50EC386AE55B360BABCD24C0C3195"),
        ("nounchr.mdl", "4B687E36836DD60DCB7ADDCFCF369AC082B339BAB76549574AC1CE2B7CCD6836"),
        ("sj.morph", "D0AF27B3863799CC2058F66C8058CB2BC0D16E8AE0DAAF42C7739B4E375523D7"),
        ("typo.dict", "AA15E48FCD32886441FC1FF9719A3109D3192E91D4B67EFBD64260610D68322D"),
    ];


    internal static bool IsSupportedPlatform =>
        (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS()) &&
        RuntimeInformation.ProcessArchitecture is Architecture.X64 or Architecture.Arm64;

    internal static string DefaultDirectory => Path.Combine(AppContext.BaseDirectory, "kiwi-" + Kiwi.Version);

    internal static void ValidateModel(string model, UiStrings strings, CancellationToken cancellationToken = default)
    {
        foreach (var (name, hash) in ModelFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = Path.Combine(model, name);
            if (!File.Exists(path))
            {
                throw new FileNotFoundException(strings.Format(strings.MissingModelFormat,
                    Kiwi.Version, name, Kiwi.ModelVariable), path);
            }

            using var file = File.OpenRead(path);
            if (!Convert.ToHexString(SHA256.HashData(file)).Equals(hash, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(strings.Format(strings.ModelHashMismatchFormat, Kiwi.Version, name));
            }
        }
    }
}
