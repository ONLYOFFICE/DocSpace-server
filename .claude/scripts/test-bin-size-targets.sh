#!/usr/bin/env bash
# Characterization test of the two bin/ size settings in Directory.Build.props (DocSpaceUseHardLinks,
# DocSpaceTrimNativeRuntimes) and of the MSBuild Copy behaviour they rely on. It builds a tiny console
# project in a scratch folder that holds the repo's Directory.Build.props, with one package that ships
# native assets for many platforms (SQLitePCLRaw.lib.e_sqlite3 2.1.11, restored from the NuGet cache or
# nuget.org). Needs the .NET SDK on PATH. Run so far in Git Bash on Windows x64 and in a Linux x64
# container (mcr.microsoft.com/dotnet/sdk:11.0); not run on macOS. No CI runs it: run it after changing
# either setting and after an SDK upgrade.
#
#   bash .claude/scripts/test-bin-size-targets.sh [parent-dir]
#
# The work goes into a new folder under parent-dir, which is left there for a look; without parent-dir it
# goes into a temporary folder, removed at the end. That folder and the NuGet cache have to be on one
# volume: between two volumes MSBuild copies, and the hard link check fails.
#
# Exit 0 when every check passes, 1 on the first failure.
set -u

REPO="$(cd "$(dirname "$0")/../.." && pwd)"
if [ -n "${1:-}" ]; then
  mkdir -p "$1" && PARENT="$(cd "$1" && pwd)" && WORK="$(mktemp -d "$PARENT/bin-size.XXXXXX")" || exit 1
  echo "work folder: $WORK"
else
  WORK="$(mktemp -d)" || exit 1
  trap 'rm -rf "$WORK"' EXIT
fi
export DOTNET_CLI_UI_LANGUAGE=en
TFM="$(sed -n 's:.*<TargetFramework>\(.*\)</TargetFramework>.*:\1:p' "$REPO/Directory.Packages.props" | head -n 1)"
[ -n "$TFM" ] || { echo "FAIL: no TargetFramework in Directory.Packages.props"; exit 1; }
unset CI TF_BUILD GITHUB_ACTIONS ContinuousIntegrationBuild DocSpaceUseHardLinks DocSpaceTrimNativeRuntimes

fail() { echo "FAIL: $*"; exit 1; }
pass() { echo "ok   $*"; }
links() { stat -c %h "$1" 2>/dev/null || stat -f %l "$1"; } # GNU, then BSD

# 1. MSBuild Copy over a hard link deletes the link first, in both modes. The settings depend on it:
#    a package update must not write through bin/ into the NuGet cache, and a rebuilt library must not
#    write into the bin/ of the projects that reference it.
C="$WORK/copy"; mkdir -p "$C/cache1" "$C/cache2" "$C/bin" "$C/lib"
echo v1 > "$C/cache1/a.dll"; echo v2 > "$C/cache2/a.dll"; echo own1 > "$C/lib/own.dll"
cat > "$C/t.proj" <<'EOF'
<Project>
  <Target Name="Link1"><Copy SourceFiles="cache1/a.dll" DestinationFolder="bin" UseHardlinksIfPossible="true" /></Target>
  <Target Name="Link2"><Copy SourceFiles="cache2/a.dll" DestinationFolder="bin" UseHardlinksIfPossible="true" /></Target>
  <Target Name="LinkOwn"><Copy SourceFiles="lib/own.dll" DestinationFolder="bin" UseHardlinksIfPossible="true" /></Target>
  <Target Name="PlainOwn"><Copy SourceFiles="obj.dll" DestinationFiles="lib/own.dll" /></Target>
</Project>
EOF
( cd "$C" && dotnet msbuild t.proj -t:Link1 -nologo -v:q ) >/dev/null || fail "Copy Link1 did not run"
[ "$(links "$C/cache1/a.dll")" = 2 ] || fail "UseHardlinksIfPossible made no hard link"
( cd "$C" && dotnet msbuild t.proj -t:Link2 -nologo -v:q ) >/dev/null || fail "Copy Link2 did not run"
[ "$(cat "$C/cache1/a.dll")" = v1 ] || fail "a linked copy of another source wrote through the link into the first source"
[ "$(cat "$C/bin/a.dll")" = v2 ] || fail "the linked copy of the second source did not arrive"
pass "a linked Copy of another source replaces the link and leaves the old source alone"
( cd "$C" && dotnet msbuild t.proj -t:LinkOwn -nologo -v:q ) >/dev/null || fail "Copy LinkOwn did not run"
echo own2 > "$C/obj.dll"; touch -t 203001010000 "$C/obj.dll"
( cd "$C" && dotnet msbuild t.proj -t:PlainOwn -nologo -v:q ) >/dev/null || fail "Copy PlainOwn did not run"
[ "$(cat "$C/lib/own.dll")" = own2 ] || fail "the plain Copy did not write the library"
[ "$(cat "$C/bin/own.dll")" = own1 ] || fail "a plain Copy over a linked file wrote through the link"
pass "a plain Copy over a linked file replaces it and leaves the other link alone"

# 2. The settings on a project with native runtimes.
P="$WORK/proj"; mkdir -p "$P"
cp "$REPO/Directory.Build.props" "$P/"
cat > "$P/App.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>$TFM</TargetFramework>
    <ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="SQLitePCLRaw.lib.e_sqlite3" Version="2.1.11" />
  </ItemGroup>
</Project>
EOF
echo 'System.Console.WriteLine("ok");' > "$P/Program.cs"
# No Directory.Packages.props above the scratch folder may switch central management back on.
printf '<Project />' > "$P/Directory.Packages.props"

build() { ( cd "$P" && rm -rf bin obj && dotnet build -nologo -v:q "$@" ) > "$WORK/build.log" 2>&1 || { cat "$WORK/build.log"; fail "build $* failed"; }; }
OUT="$P/bin/Debug/$TFM"
SDK_RID="$( (cd "$P" && dotnet msbuild App.csproj -nologo -getProperty:NETCoreSdkPortableRuntimeIdentifier) | tr -d '\r')"
[ -n "$SDK_RID" ] || fail "no portable runtime identifier of the SDK"
ARCH="${SDK_RID##*-}"
# A platform no SDK runs on: its folder is the sign of a build that copied every platform.
FOREIGN=browser-wasm

build
[ -f "$OUT/runtimes/$SDK_RID/native/e_sqlite3.dll" ] || [ -n "$(ls "$OUT/runtimes/$SDK_RID/native" 2>/dev/null)" ] || fail "no native asset for the SDK platform $SDK_RID"
[ -n "$(ls "$OUT/runtimes/linux-$ARCH/native" 2>/dev/null)" ] || fail "no native asset for linux-$ARCH (docker mode)"
for rid in "$FOREIGN" osx-arm64 linux-s390x linux-musl-x64 win-x86; do
  [ "$rid" != "$SDK_RID" ] || continue
  [ ! -d "$OUT/runtimes/$rid" ] || fail "runtimes/$rid is still copied"
done
pass "default build keeps $SDK_RID and linux-$ARCH only: $(ls "$OUT/runtimes" | tr '\n' ' ')"
f="$(find "$OUT/runtimes/linux-$ARCH" -type f | head -n 1)"
[ "$(links "$f")" -gt 1 ] || fail "package file $f is a copy, not a hard link"
[ "$(links "$OUT/App.dll")" = 1 ] || fail "the project's own output is a hard link"
pass "package files are hard links, the project's own output is a copy"
( cd "$P" && dotnet "$OUT/App.dll" ) | grep -q ok || fail "the built app does not run"
pass "the built app runs"

build -p:DocSpaceTrimNativeRuntimes=false
[ -d "$OUT/runtimes/$FOREIGN" ] || fail "DocSpaceTrimNativeRuntimes=false still trims"
pass "-p:DocSpaceTrimNativeRuntimes=false copies every platform"

build -p:CI=true
[ -d "$OUT/runtimes/$FOREIGN" ] || fail "CI=true still trims"
f="$(find "$OUT/runtimes/linux-$ARCH" -type f | head -n 1)"
[ "$(links "$f")" = 1 ] || fail "CI=true still makes hard links"
pass "CI=true copies every platform, without links"

( cd "$P" && rm -rf bin obj out && dotnet build -nologo -v:q -o out ) > "$WORK/build.log" 2>&1 || { cat "$WORK/build.log"; fail "build -o failed"; }
[ -d "$P/out/runtimes/$FOREIGN" ] || fail "build -o trims"
f="$(find "$P/out/runtimes/linux-$ARCH" -type f | head -n 1)"
[ "$(links "$f")" = 1 ] || fail "build -o output holds hard links"
pass "dotnet build -o (a package folder, buildtools build-services.sh) copies every platform, without links"

( cd "$P" && rm -rf bin obj && dotnet publish -nologo -v:q -o pub ) > "$WORK/build.log" 2>&1 || { cat "$WORK/build.log"; fail "publish failed"; }
[ -d "$P/pub/runtimes/$FOREIGN" ] || fail "publish trims"
f="$(find "$P/pub/runtimes/linux-$ARCH" -type f | head -n 1)"
[ "$(links "$f")" = 1 ] || fail "publish output holds hard links"
pass "dotnet publish copies every platform, without links"

# dotnet publish sets _IsPublishing; the Publish target called any other way does not.
( cd "$P" && rm -rf bin obj && dotnet build -nologo -v:q -t:Publish ) > "$WORK/build.log" 2>&1 || { cat "$WORK/build.log"; fail "build -t:Publish failed"; }
[ -d "$OUT/publish/runtimes/$FOREIGN" ] || fail "build -t:Publish trims the published files"
f="$(find "$OUT/publish/runtimes/linux-$ARCH" -type f | head -n 1)"
[ "$(links "$f")" = 1 ] || fail "build -t:Publish output holds hard links"
[ ! -d "$OUT/runtimes/$FOREIGN" ] || fail "build -t:Publish does not trim bin/"
pass "dotnet build -t:Publish publishes every platform, without links, and still trims bin/"

# 3. Which platforms are kept, for SDKs and assets this machine does not have. The SDK's identifiers come
#    from the command line, the assets from a target of the project. UseAppHost=false: the SDK refuses to
#    look for an app host of a platform it does not know (NETSDK1083).
cat > "$P/Fake.targets" <<'EOF'
<Project>
  <Target Name="FakeAssets" AfterTargets="ResolvePackageAssets" BeforeTargets="DocSpaceTrimNativeRuntimes">
    <ItemGroup>
      <_FakeRid Include="unix-x64;unix-arm64;alpine.3.20-x64" />
      <RuntimeTargetsCopyLocalItems Include="fake/%(_FakeRid.Identity)/native/fake.so" RuntimeIdentifier="%(_FakeRid.Identity)" AssetType="native" CopyLocal="true" DestinationSubDirectory="runtimes/%(_FakeRid.Identity)/native/" />
    </ItemGroup>
  </Target>
  <Target Name="ListKept" DependsOnTargets="ResolveLockFileCopyLocalFiles">
    <Message Importance="high" Text="kept:%(ReferenceCopyLocalPaths.RuntimeIdentifier);" />
  </Target>
</Project>
EOF
FAKE="$P/Fake.targets"
! command -v cygpath > /dev/null || FAKE="$(cygpath -m "$FAKE")"
kept() {
  ( cd "$P" && dotnet msbuild App.csproj -nologo -v:m -t:ListKept -p:UseAppHost=false "-p:CustomAfterMicrosoftCommonTargets=$FAKE" \
      "-p:NETCoreSdkRuntimeIdentifier=$1" "-p:NETCoreSdkPortableRuntimeIdentifier=$2" ) \
    | tr -d '\r' | sed -n 's/^ *kept:\(..*\);$/\1/p' | LC_ALL=C sort | tr '\n' ' '
}
expect() {
  got="$(kept "$1" "$2")"
  [ "$got" = "$3 " ] || fail "SDK $1 (portable $2) keeps '$got', expected '$3 '"
  pass "SDK $1 (portable $2) keeps $3"
}
expect alpine.3.20-x64 linux-musl-x64 "alpine.3.20-x64 linux-musl-x64 linux-x64 unix-x64"
expect osx-arm64 osx-arm64 "linux-arm64 osx-arm64 unix-arm64"
expect win-x64 win-x64 "linux-x64 unix-x64 win-x64"

echo "all checks passed"
