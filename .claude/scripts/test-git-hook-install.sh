#!/usr/bin/env bash
# Characterization test of the DocSpaceInstallGitHooks target in Directory.Build.props and of the
# lefthook 2.3.2 behaviour it relies on. It builds two tiny projects (ASC.Common and Other) in a
# scratch git repo that holds the repo's Directory.Build.props and lefthook.yml, so it never touches
# the hooks of this clone. Needs git, the .NET SDK and Node.js (npx) on PATH, and network on the
# first run (npx fetches lefthook@2.3.2 and @fission-ai/openspec@2.3.0). Written for GNU and BSD stat and sed, run only in Git Bash on
# Windows so far. No CI runs it: run it after changing the target or lefthook.yml, and after raising
# either version.
#
#   bash .claude/scripts/test-git-hook-install.sh [scratch-dir]
#
# Exit 0 when every check passes, 1 on the first failure.
set -u

REPO="$(cd "$(dirname "$0")/../.." && pwd)"
if [ -n "${1:-}" ]; then WORK="$1"; mkdir -p "$WORK"; else WORK="$(mktemp -d)"; trap 'rm -rf "$WORK"' EXIT; fi
LEFTHOOK="npx -y lefthook@2.3.2"
export OPENSPEC_TELEMETRY=0
# The build output is matched in English ("Warning(s)", ": warning ").
export DOTNET_CLI_UI_LANGUAGE=en
# The target framework of the repo (Directory.Packages.props), so the test follows a TFM change.
TFM="$(sed -n 's:.*<TargetFramework>\(.*\)</TargetFramework>.*:\1:p' "$REPO/Directory.Packages.props" | head -n 1)"
[ -n "$TFM" ] || { echo "FAIL: no TargetFramework in Directory.Packages.props"; exit 1; }
STAMP_REL="common/ASC.Common/obj/Debug/$TFM/docspace-git-hooks.stamp"
unset CI TF_BUILD GITHUB_ACTIONS ContinuousIntegrationBuild DocSpaceSkipGitHooks

fail() { echo "FAIL: $*"; exit 1; }
pass() { echo "ok   $*"; }

# A scratch repo at $1 with the repo's props and lefthook.yml and the two projects ($2: their TFM).
make_repo() {
  rm -rf "$1"; mkdir -p "$1/common/ASC.Common" "$1/common/Other"
  cp "$REPO/Directory.Build.props" "$REPO/lefthook.yml" "$1/"
  for p in ASC.Common Other; do
    printf '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>%s</TargetFramework></PropertyGroup></Project>\n' "${2:-$TFM}" > "$1/common/$p/$p.csproj"
    echo 'class C {}' > "$1/common/$p/C.cs"
  done
  git init -q "$1"
}

# Runs `dotnet $VERB` (build by default) on project $2 of repo $1 with the extra arguments; the
# output is in $OUT.
build() {
  local dir="$1" proj="$2"; shift 2
  OUT="$(cd "$dir" && dotnet "${VERB:-build}" "common/$proj" -nologo -v:m "$@" 2>&1)" || { echo "$OUT"; fail "${VERB:-build} of $proj failed"; }
  echo "$OUT" | grep -qE "[1-9][0-9]* Warning\(s\)|: warning " && { echo "$OUT"; fail "${VERB:-build} of $proj has warnings"; }
  return 0
}
said() { echo "$OUT" | grep -q "$1"; }
mtime() { stat -c %Y "$1" 2>/dev/null || stat -f %m "$1"; }
touch_later() { sleep 1; touch "$1"; }

# --- lefthook 2.3.2 itself ---------------------------------------------------------------------
R="$WORK/lefthook"
make_repo "$R"
(cd "$R" && $LEFTHOOK install >/dev/null 2>&1) || fail "lefthook install in a plain repo"
grep -q LEFTHOOK "$R/.git/hooks/pre-push" || fail "a lefthook hook carries the LEFTHOOK fingerprint"
pass "lefthook: an installed hook carries the LEFTHOOK fingerprint"
before=$(mtime "$R/.git/hooks/pre-push"); sleep 1
(cd "$R" && $LEFTHOOK install >/dev/null 2>&1)
[ "$(mtime "$R/.git/hooks/pre-push")" -gt "$before" ] || fail "lefthook rewrites an unchanged hook on install"
pass "lefthook: install rewrites the hook even when nothing changed"

# The installed hook finds lefthook only where install saw it (the npx cache) or on PATH. Pointed at
# a binary that is gone, it prints "Can't find lefthook in PATH" and exits 0, so the push goes on.
sed 's#[^ "]*/lefthook[^ "/]*/bin/lefthook\(\.exe\)\{0,1\}#/nonexistent/lefthook#g' "$R/.git/hooks/pre-push" > "$WORK/pre-push.gone"
out="$(cd "$R" && PATH=/usr/bin:/bin sh "$WORK/pre-push.gone" origin url </dev/null 2>&1)"; code=$?
echo "$out" | grep -q "Can't find lefthook in PATH" && [ "$code" = 0 ] || { echo "$out"; fail "a hook whose lefthook is gone passes the push"; }
pass "lefthook: a hook whose lefthook binary is gone prints \"Can't find lefthook in PATH\" and exits 0"

make_repo "$R"
printf '#!/bin/sh\necho mine\n' > "$R/.git/hooks/pre-push"
(cd "$R" && $LEFTHOOK install >/dev/null 2>&1)
[ -f "$R/.git/hooks/pre-push.old" ] || fail "lefthook renames a foreign hook to pre-push.old"
out="$(cd "$R" && sh .git/hooks/pre-push origin url </dev/null 2>&1)"
echo "$out" | grep -q "^mine" && fail "the hook lefthook installed does not run pre-push.old"
pass "lefthook: install renames a foreign pre-push hook to pre-push.old, which its hook does not run"

make_repo "$R"; mkdir "$R/hk"; git -C "$R" config core.hooksPath hk
(cd "$R" && $LEFTHOOK install >/dev/null 2>&1) && fail "lefthook install refuses a set core.hooksPath"
pass "lefthook: install exits non-zero when core.hooksPath is set"

# lefthook.yml's glob on pre-push: the step runs when HEAD differs from the upstream under openspec/,
# is skipped otherwise, and runs on the first push of a branch without an upstream.
R="$WORK/push"
make_repo "$R"
sed "s#^\( *run:\).*#\1 echo OPENSPEC-STEP-RAN#" "$R/lefthook.yml" > "$R/lefthook.yml.tmp" && mv "$R/lefthook.yml.tmp" "$R/lefthook.yml"
rm -rf "$WORK/push-remote.git"; git init -q --bare "$WORK/push-remote.git"
( cd "$R" && git -c user.name=t -c user.email=t@t commit -q --allow-empty -m base \
  && git remote add origin "$WORK/push-remote.git" && git push -q -u origin HEAD:main 2>/dev/null \
  && git branch -q -m main && git branch -q -u origin/main && $LEFTHOOK install >/dev/null 2>&1 ) || fail "push fixture"
echo a > "$R/readme.txt"; ( cd "$R" && git add -A && git -c user.name=t -c user.email=t@t commit -qm a )
( cd "$R" && git push 2>&1 ) | grep -q OPENSPEC-STEP-RAN && fail "a push without openspec/ changes skips the step"
mkdir -p "$R/openspec"; echo b > "$R/openspec/x.md"; ( cd "$R" && git add -A && git -c user.name=t -c user.email=t@t commit -qm b )
( cd "$R" && git push 2>&1 ) | grep -q OPENSPEC-STEP-RAN || fail "a push with openspec/ changes runs the step"
( cd "$R" && git checkout -q -b fresh && echo c >> readme.txt && git -c user.name=t -c user.email=t@t commit -qam c )
( cd "$R" && git push origin fresh 2>&1 ) | grep -q OPENSPEC-STEP-RAN || fail "the first push of a branch without an upstream runs the step"
pass "lefthook.yml: the step runs only for openspec/ changes, and on a first push without an upstream"

# A failing step stops the push; LEFTHOOK=0 skips the hook.
sed "s#^\( *run:\).*#\1 exit 1#" "$R/lefthook.yml" > "$R/lefthook.yml.tmp" && mv "$R/lefthook.yml.tmp" "$R/lefthook.yml"
echo d >> "$R/openspec/x.md"; ( cd "$R" && git -c user.name=t -c user.email=t@t commit -qam d )
( cd "$R" && git push origin fresh >/dev/null 2>&1 ) && fail "a failing step stops the push"
( cd "$R" && LEFTHOOK=0 git push origin fresh >/dev/null 2>&1 ) || fail "LEFTHOOK=0 skips the hook"
pass "lefthook: a failing step stops the push, LEFTHOOK=0 lets it through"

# --- OpenSpec 2.3.0, the command of lefthook.yml ------------------------------------------------
# --strict fails a spec whose requirement text is over 500 characters; without it the spec passes.
OS="$WORK/openspec"; rm -rf "$OS"; mkdir -p "$OS/openspec/specs/cap"
write_spec() {
  printf '# cap Specification\n\n## Purpose\n\nA capability that the hook test writes to see how strict validation treats it.\n\n## Requirements\n\n### Requirement: One rule\n\nThe system SHALL %s.\n\n#### Scenario: A case\n\n- **WHEN** a call is made\n- **THEN** the system answers\n' "$1" > "$OS/openspec/specs/cap/spec.md"
}
STRICT="$(sed -n 's#^ *run: *\(.*\)$#\1#p' "$REPO/lefthook.yml")"
case "$STRICT" in *"validate --all --strict"*) ;; *) fail "lefthook.yml runs validate --all --strict" ;; esac
write_spec "answer the call"
( cd "$OS" && eval "$STRICT" >/dev/null 2>&1 ) || fail "a short requirement passes the command of lefthook.yml"
write_spec "$(printf 'answer the call %.0s' $(seq 1 40))"
( cd "$OS" && eval "$STRICT" >/dev/null 2>&1 ) && fail "a requirement over 500 characters fails the command of lefthook.yml"
( cd "$OS" && eval "${STRICT/ --strict/}" >/dev/null 2>&1 ) || fail "without --strict a requirement over 500 characters passes"
pass "openspec: validate --strict fails a requirement over 500 characters, without --strict it passes"

# --- the target --------------------------------------------------------------------------------
R="$WORK/target"
make_repo "$R"
HOOK="$R/.git/hooks/pre-push"

build "$R" Other
[ -f "$HOOK" ] && fail "a build of another project installs nothing"
pass "target: only ASC.Common installs"

CI=true build "$R" ASC.Common
[ -f "$HOOK" ] && fail "CI=true installs nothing"
build "$R" ASC.Common -p:DocSpaceSkipGitHooks=true
[ -f "$HOOK" ] && fail "DocSpaceSkipGitHooks=true installs nothing"
pass "target: skipped with CI=true and -p:DocSpaceSkipGitHooks=true"

CI=false build "$R" ASC.Common
said "Git hooks installed" && grep -q LEFTHOOK "$HOOK" || fail "CI=false still installs"
pass "target: CI=false installs the hook"

h=$(mtime "$HOOK"); sleep 1
build "$R" ASC.Common
said "Git hooks" && fail "a second build runs the install again"
[ "$(mtime "$HOOK")" = "$h" ] || fail "a second build rewrites the hook"
pass "target: a second build leaves a current hook alone"

rm -f "$HOOK"
build "$R" ASC.Common
said "Git hooks installed" && grep -q LEFTHOOK "$HOOK" || fail "a hook deleted after a good install is installed again"
pass "target: a hook deleted after a good install is installed again"

# The npx cache cleared: the hook's absolute path to the lefthook binary is gone.
grep -q "/_npx/" "$HOOK" || fail "the installed hook calls lefthook from the npx cache"
sed 's#[^ "]*/_npx/[^ "]*/bin/lefthook\(\.exe\)\{0,1\}#/nonexistent/_npx/0/node_modules/lefthook-gone/bin/lefthook#g' "$HOOK" > "$HOOK.tmp" && mv "$HOOK.tmp" "$HOOK"
build "$R" ASC.Common
said "Git hooks installed" && ! grep -q /nonexistent/ "$HOOK" || fail "a hook whose npx lefthook is gone is installed again"
pass "target: a hook whose lefthook binary left the npx cache is installed again"

rm -f "$HOOK"
VERB=publish build "$R" ASC.Common
[ -f "$HOOK" ] && fail "dotnet publish of a project installs nothing"
printf '<Solution>\n  <Project Path="common/ASC.Common/ASC.Common.csproj" />\n</Solution>\n' > "$R/All.slnx"
OUT="$(cd "$R" && dotnet publish All.slnx -nologo -v:m 2>&1)" || { echo "$OUT"; fail "publish of a solution"; }
[ -f "$HOOK" ] && fail "dotnet publish of a solution installs nothing"
rm -f "$R/All.slnx"
build "$R" ASC.Common
said "Git hooks installed" || fail "a build after a publish installs"
pass "target: dotnet publish (a project or a solution) installs nothing"

touch_later "$R/lefthook.yml"
build "$R" ASC.Common
said "Git hooks installed" || fail "a newer lefthook.yml reinstalls"
build "$R" ASC.Common
said "Git hooks" && fail "the build after a reinstall runs it again"
pass "target: a newer lefthook.yml reinstalls once"

rm -f "$HOOK"; printf '#!/bin/sh\necho mine\n' > "$HOOK"; touch_later "$R/lefthook.yml"
build "$R" ASC.Common
said "is not a lefthook hook" || fail "a foreign hook is reported"
grep -q "echo mine" "$HOOK" && [ ! -f "$HOOK.old" ] || fail "a foreign hook is kept as it is"
build "$R" ASC.Common
said "Git hooks" && fail "a foreign hook is reported once"
rm -f "$HOOK"
build "$R" ASC.Common
said "Git hooks installed" && grep -q LEFTHOOK "$HOOK" || fail "a removed foreign hook is replaced on the next build"
pass "target: a foreign hook is kept and reported once; once removed, the next build installs"

rm -f "$HOOK"; mkdir -p "$R/hk"; git -C "$R" config core.hooksPath hk
build "$R" ASC.Common
said "Git hooks not installed: .npx -y lefthook@2.3.2 install. exited with" || fail "a refused install is reported"
[ -f "$R/hk/pre-push" ] && fail "a refused install writes no hook"
build "$R" ASC.Common
said "Git hooks" && fail "a refused install is not repeated"
# lefthook.yml older than both stamps, so only the age of the refusal decides.
touch -d "3 days ago" "$R/lefthook.yml"
touch -d "23 hours ago" "$R/$STAMP_REL"
build "$R" ASC.Common
said "Git hooks" && fail "a refusal younger than a day is not repeated"
touch -d "25 hours ago" "$R/$STAMP_REL"
build "$R" ASC.Common
said "Git hooks not installed" || fail "a refusal older than a day is retried"
build "$R" ASC.Common
said "Git hooks" && fail "the retried refusal is not repeated"
touch_later "$R/lefthook.yml"
build "$R" ASC.Common
said "Git hooks not installed" || fail "a newer lefthook.yml retries a refused install"
pass "target: a refused install (core.hooksPath) is reported once and retried after a day or after lefthook.yml changes"

[ -f "$R/$STAMP_REL" ] || fail "a refused install leaves its stamp in $STAMP_REL"
(cd "$R" && dotnet clean common/ASC.Common -nologo -v:q >/dev/null 2>&1)
[ -f "$R/$STAMP_REL" ] && fail "dotnet clean deletes the stamp"
build "$R" ASC.Common
said "Git hooks not installed" || fail "a clean retries the install"
git -C "$R" config --unset core.hooksPath
pass "target: dotnet clean deletes the stamp and the next build retries"

rm -f "$HOOK" "$R/$STAMP_REL"
DOTNET_DIR="$(dirname "$(command -v dotnet)")"; GIT_DIR_BIN="$(dirname "$(command -v git)")"
PATH="$DOTNET_DIR:$GIT_DIR_BIN:/usr/bin:/bin" build "$R" ASC.Common
if PATH="$DOTNET_DIR:$GIT_DIR_BIN:/usr/bin:/bin" command -v npx >/dev/null; then
  echo "skip no-Node.js check: npx is in $DOTNET_DIR, $GIT_DIR_BIN, /usr/bin or /bin"
else
  said "Git hooks not installed" && [ ! -f "$HOOK" ] || fail "an install without Node.js is reported"
  pass "target: an install without Node.js is reported and does not fail the build"
fi

rm -f "$R/$STAMP_REL"
if PATH="$DOTNET_DIR:/usr/bin:/bin" command -v git >/dev/null; then
  echo "skip no-git check: git is in $DOTNET_DIR, /usr/bin or /bin"
else
  PATH="$DOTNET_DIR:/usr/bin:/bin" build "$R" ASC.Common
  said "Git hooks" && fail "without git the build says nothing"
  [ -f "$HOOK" ] && fail "without git nothing is installed"
  pass "target: without git it does nothing"
fi

rm -rf "$R/.git"
build "$R" ASC.Common
said "Git hooks" && fail "a folder without .git installs nothing"
pass "target: skipped without .git"

# An npm cache path with a space: the hook names the binary in single quotes.
R="$WORK/npm-space"
make_repo "$R"
npm_config_cache="$WORK/npm cache" build "$R" ASC.Common
said "Git hooks installed" && grep -q "'[^']*/npm cache/_npx/" "$R/.git/hooks/pre-push" || fail "an npm cache path with a space installs a hook that quotes it"
npm_config_cache="$WORK/npm cache" build "$R" ASC.Common
said "Git hooks" && fail "a hook with a quoted npx path is current on the next build"
pass "target: a hook whose npx path is quoted (a space in the npm cache path) is left alone"

R="$WORK/it's here"
make_repo "$R"
build "$R" ASC.Common
said "Git hooks installed" || fail "a path with an apostrophe installs"
pass "target: a repo path with an apostrophe builds and installs"

# The MSBuild of SDK 10 (18.9) allows fewer property functions than that of SDK 11: it refused
# GetLastWriteTimeUtc.
SDK10="$(dotnet --list-sdks | sed -n 's/^\(10\.[0-9.]*\) .*/\1/p' | tail -n 1)"
if [ -z "$SDK10" ]; then
  echo "skip SDK 10 check: no .NET SDK 10 installed"
else
  R="$WORK/sdk10"
  make_repo "$R" net10.0
  printf '{"sdk":{"version":"%s","rollForward":"disable"}}\n' "$SDK10" > "$R/global.json"
  build "$R" ASC.Common
  said "Git hooks installed" || fail "SDK $SDK10 builds the target and installs"
  pass "target: SDK $SDK10 builds and installs"
fi

echo "all checks passed"
