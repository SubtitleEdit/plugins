"""Prepare the Kiwi library and base model that the plugin packages bundle.

    python kiwi.py prepare <rid> <destination> [--library <path>]
        Downloads the official Kiwi release archive for <rid> and the base model,
        verifies their SHA-256 hashes and writes <destination>/<library> and
        <destination>/models/cong/base. Kiwi publishes no Windows ARM64 build, so
        win-arm64 needs --library with a kiwi.dll from build-win-arm64.

    python kiwi.py build-win-arm64 <kiwi-source> <output-directory>
        Builds kiwi.dll for Windows ARM64 from a checkout of the Kiwi release
        revision. Run it on a Windows ARM64 machine with Visual Studio.
"""
import argparse
import hashlib
import io
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tarfile
import urllib.request
import zipfile

VERSION = "0.25.0"
RELEASE = f"https://github.com/bab2min/Kiwi/releases/download/v{VERSION}/"
MODEL = (f"kiwi_model_v{VERSION}_base.tgz",
         "2b32096ce9f48da6aaaf486db01ff46834e7e3dcb92f507879d35e3d2180a2dc")
MODEL_DIRECTORY = "models/cong/base/"

# rid -> (official archive, SHA-256, library inside the archive, bundled library name)
LIBRARIES = {
    "linux-x64": (f"kiwi_lnx_x86_64_v{VERSION}.tgz",
                  "8c192e59f0c9c9cead291acbdb5b78495a6f6a35f19d270abea161d26706a174",
                  f"lib/libkiwi.so.{VERSION}", "libkiwi.so"),
    "linux-arm64": (f"kiwi_lnx_aarch64_v{VERSION}.tgz",
                    "56e71c46f5ffb16334c169b0bbbd6f16a77cb28e0c1ba9bc4f3c09a60034eb3e",
                    f"lib/libkiwi.so.{VERSION}", "libkiwi.so"),
    "osx-x64": (f"kiwi_mac_x86_64_v{VERSION}.tgz",
                "698e3130f9925384dd730cfbda66b075ce1aa48d9db256a191a7a5f1f681f1f2",
                f"lib/libkiwi.{VERSION}.dylib", "libkiwi.dylib"),
    "osx-arm64": (f"kiwi_mac_arm64_v{VERSION}.tgz",
                  "969d20b34ba8706378f005cb3543f8183d5d0ed70cd35949c3dea09139c56272",
                  f"lib/libkiwi.{VERSION}.dylib", "libkiwi.dylib"),
    "win-x64": (f"kiwi_win_x64_v{VERSION}.zip",
                "f7f38f04dcba1b5192c7bcc16e9d948620d44e603e80d296db0a5b60dc756d85",
                "lib/kiwi.dll", "kiwi.dll"),
}
RIDS = [*LIBRARIES, "win-arm64"]


def download(name: str, sha256: str) -> bytes:
    with urllib.request.urlopen(RELEASE + name, timeout=300) as response:
        data = response.read()
    digest = hashlib.sha256(data).hexdigest()
    if digest != sha256:
        raise RuntimeError(f"{name}: SHA-256 {digest} does not match {sha256}")
    return data


def prepare(rid: str, destination: Path, library: Path | None) -> None:
    destination.mkdir(parents=True, exist_ok=True)
    if rid == "win-arm64":
        if library is None:
            raise SystemExit("win-arm64 needs --library: Kiwi publishes no Windows ARM64 build.")
        shutil.copyfile(library, destination / "kiwi.dll")
    else:
        if library is not None:
            raise SystemExit(f"{rid} uses the official Kiwi build; --library is only for win-arm64.")
        archive, sha256, member, name = LIBRARIES[rid]
        data = download(archive, sha256)
        if archive.endswith(".zip"):
            content = zipfile.ZipFile(io.BytesIO(data)).read(member)
        else:
            with tarfile.open(fileobj=io.BytesIO(data)) as tar:
                content = tar.extractfile(member).read()
        (destination / name).write_bytes(content)

    with tarfile.open(fileobj=io.BytesIO(download(*MODEL))) as tar:
        members = [entry for entry in tar.getmembers()
                   if entry.isfile() and entry.name.startswith(MODEL_DIRECTORY)]
        if not members:
            raise RuntimeError(f"{MODEL[0]} has no {MODEL_DIRECTORY}")
        tar.extractall(destination, members=members, filter="data")


def build_win_arm64(source: Path, output: Path) -> None:
    if sys.platform != "win32":
        raise SystemExit("build-win-arm64 must run on Windows ARM64 with Visual Studio.")

    # Use streamvbyte's scalar path with MSVC ARM64. This revision includes x86
    # intrinsics for every MSVC target and assumes GNU macros for NEON.
    header = source / "third_party/streamvbyte/src/streamvbyte_isadetection.h"
    content = header.read_text()
    arm = "#if defined(__aarch64__) || defined(_M_ARM64) || defined(_M_ARM64EC)"
    sse = "#include <tmmintrin.h>\n#include <smmintrin.h>"
    if content.count(arm) != 1 or content.count(sse) != 1:
        raise RuntimeError("Review the streamvbyte MSVC ARM64 patch")
    content = content.replace(
        arm, "#if (defined(__aarch64__) || defined(_M_ARM64) || defined(_M_ARM64EC)) && !defined(_MSC_VER)")
    header.write_text(content.replace(sse, "#if defined(_M_IX86) || defined(_M_AMD64)\n" + sse + "\n#endif"))

    vswhere = Path(os.environ["ProgramFiles(x86)"]) / "Microsoft Visual Studio/Installer/vswhere.exe"
    vs_version = subprocess.check_output(
        [str(vswhere), "-latest", "-property", "installationVersion"], text=True).strip().split(".")[0]
    generator = {"17": "Visual Studio 17 2022", "18": "Visual Studio 18 2026"}[vs_version]
    build = source / "build"
    subprocess.run([
        "cmake", "-S", str(source), "-B", str(build), "-G", generator, "-A", "ARM64",
        "-DCMAKE_BUILD_TYPE=Release",
        # MSVC aliases distinct NEON vector types, which makes Kiwi's NEON overloads
        # collide. Keep the ARM64 binary target and use Kiwi's scalar code, without
        # CPU dispatch that would still select the NEON code.
        "-DKIWI_CPU_ARCH=other", "-DKIWI_USE_CPUINFO=OFF",
        "-DKIWI_BUILD_DYNAMIC=ON", "-DKIWI_BUILD_CLI=OFF", "-DKIWI_BUILD_EVALUATOR=OFF",
        "-DKIWI_BUILD_MODEL_BUILDER=OFF", "-DKIWI_BUILD_TEST=OFF", "-DKIWI_USE_MIMALLOC=OFF",
    ], check=True)
    subprocess.run(["cmake", "--build", str(build), "--config", "Release", "--target", "kiwi",
                    "--parallel", "2"], check=True)
    output.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(build / "Release" / "kiwi.dll", output / "kiwi.dll")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest="command", required=True)
    prepare_command = commands.add_parser("prepare")
    prepare_command.add_argument("rid", choices=RIDS)
    prepare_command.add_argument("destination", type=Path)
    prepare_command.add_argument("--library", type=Path)
    build_command = commands.add_parser("build-win-arm64")
    build_command.add_argument("source", type=Path)
    build_command.add_argument("output", type=Path)
    arguments = parser.parse_args()
    if arguments.command == "prepare":
        prepare(arguments.rid, arguments.destination, arguments.library)
    else:
        build_win_arm64(arguments.source, arguments.output)


if __name__ == "__main__":
    main()
