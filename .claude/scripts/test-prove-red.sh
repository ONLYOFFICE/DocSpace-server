#!/usr/bin/env bash
# Checks prove-red.sh in a throwaway repository with a stand-in for `dotnet`: --before, --each, and the
# modes that take a change away (uncommitted, --commit, --since, --patch, --mutate). Not covered: --exclude, exit 5. Needs git and bash only, starts no stack and takes seconds. No CI runs
# it: run it by hand after a change to prove-red.sh.
#
# Usage, from anywhere: .claude/scripts/test-prove-red.sh

set -uo pipefail

script=$(CDPATH='' cd -- "$(dirname -- "$0")" && pwd)/prove-red.sh
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
problems=0

# The stand-in: `build` copies the product to the "binary" and fails when it holds BROKEN; `test` reads the
# binary, so a missing rebuild shows: it passes when that holds "Limit = 5" and fails otherwise, and then keeps
# the text it failed on in $SEEN. Each call is logged, which is how the runs and builds are counted.
mkdir -p "$work/bin"
cat > "$work/bin/dotnet" <<'EOF'
#!/usr/bin/env bash
echo "$*" >> "$CALLS"
code=common/Lib/Code.cs
case "$1" in
    build)
        if grep -q BROKEN "$code"; then echo "Code.cs(1,1): error CS0001: broken"; exit 1; fi
        cp "$code" "$BINARY" ;;
    test)
        case "$*" in
            *NoSuch*) echo "Test run summary: Zero tests ran"; echo "  total: 0"; exit 8 ;;
            *Crash*) echo "host crashed"; exit 134 ;;
            *Interrupt*) if [ "$(grep -c '^test' "$CALLS")" -eq 2 ]; then kill -TERM "$PPID"; fi ;;
        esac
        if grep -q "Limit = 5;" "$BINARY"; then
            printf 'Test run summary: Passed!\n  total: 3\n  failed: 0\n'
        else
            cp "$BINARY" "$SEEN"
            printf 'failed N.LimitTests.AtTheLimit(value: 5) (1ms)\n    from T.dll (net11.0|x64)\n  from 5 to 4\n  at LimitTests\n'
            printf 'failed N.LimitTests.NoMessage (1ms)\n    from T.dll (net11.0|x64)\n'
            printf 'Test run summary: Failed!\n  total: 3\n  failed: 2\n'
            exit 2
        fi ;;
esac
EOF
chmod +x "$work/bin/dotnet"
export PATH="$work/bin:$PATH" CALLS="$work/calls" BINARY="$work/binary" SEEN="$work/seen"

mkdir -p "$work/repo/common/Lib" "$work/repo/common/Tests/T"
cd "$work/repo" || exit 1
git init -q .
git config user.email test@example.invalid
git config user.name test
git config core.autocrlf false
printf 'Limit = 4;\nOther = 1;\n' > common/Lib/Code.cs
echo '<Project />' > common/Tests/T/T.csproj
echo '<Project />' > common/Lib/Other.csproj
git add . && git commit -qm base
T=common/Tests/T/T.csproj
C=common/Lib/Code.cs

# expect NAME CODE RUNS TEXT ARGS...: the exit code, the number of test runs and a text of the output; the
# product file is as it was, and the binary is the one of that file, unless $stale says it may not be.
stale=0
expect() {
    local name=$1 code=$2 runs=$3 text=$4 out got n why=""
    shift 4
    cp "$C" "$work/was"
    cp "$C" "$BINARY"
    : > "$CALLS"
    out=$("$BASH" "$script" "$@" 2>&1)
    got=$?
    n=$(grep -c '^test' "$CALLS")
    [ "$got" -eq "$code" ] || why="$why; exit $got, expected $code"
    [ "$n" -eq "$runs" ] || why="$why; $n test run(s), expected $runs"
    [ "${out#*"$text"}" != "$out" ] || why="$why; expected text: $text"
    cmp -s "$C" "$work/was" || why="$why; the product file is changed"
    [ "$stale" = 1 ] || cmp -s "$C" "$BINARY" || why="$why; the binary is not the one of the product file"
    if [ -n "$why" ]; then
        echo "FAILED: $name: ${why#; }"
        printf '%s\n' "$out" | sed 's/^/    /'
        problems=$((problems + 1))
    else
        echo "ok: $name"
    fi
}

# seen NAME: the text the last red run was given is, byte for byte, the one on stdin.
seen() {
    cat > "$work/expected"
    if cmp -s "$SEEN" "$work/expected"; then
        echo "ok: $1"
    else
        echo "FAILED: $1: the red run saw another text:"
        diff "$work/expected" "$SEEN" | sed 's/^/    /'
        problems=$((problems + 1))
    fi
}

# The code still has the defect.
expect "before: red, one run" 0 1 "RED before the fix: 2 of 3 failed" --before --test $T
expect "before: the line for the commit names project and tests" 0 1 \
    "RED before the fix: 2 of 3 failed in T.csproj: LimitTests.AtTheLimit, LimitTests.NoMessage" --before --test $T
expect "before: the reason is the message, not the assembly; none for a test without one" 0 1 "(1ms)
      from 5 to 4
  N.LimitTests.NoMessage (1ms)

" --before --test $T
expect "before: no test matched" 4 1 "NO TESTS RAN" --before --test $T -- --filter-class NoSuch
expect "before: the host crashed" 4 1 "NO RESULT" --before --test $T -- --filter-class Crash
expect "before: refuses a mutation" 2 0 "takes nothing away" --before --mutate "$C:Limit = 4=>Limit = 3" --test $T
expect "each: not green without a mutation stops at once" 4 1 "NOT GREEN WITHOUT A MUTATION" \
    --each --mutate "$C:Limit = 4=>Limit = 3" --test $T
expect "each: needs a mutation" 2 0 "--each needs --mutate" --each --test $T

# The fix is in the working tree.
printf 'Limit = 5;\nOther = 1;\n' > $C
expect "before: the fix is in already" 1 1 "GREEN ALREADY" --before --test $T
expect "before: names the product changes in place" 1 1 "Uncommitted product changes are in place (1 file(s))" --before --test $T
expect "uncommitted change: red, then green" 0 2 "RED as expected: 2 of 3 failed" --test $T
git add . && git commit -qm fix
expect "commit: red, then green" 0 2 "RED as expected: 2 of 3 failed" --commit HEAD --test $T
expect "commit: the line for the commit names the tests" 0 2 "in T.csproj: LimitTests.AtTheLimit, LimitTests.NoMessage" --commit HEAD --test $T
git diff HEAD^ HEAD > "$work/fix.patch"
expect "patch: red, then green" 0 2 "RED as expected: 2 of 3 failed" --patch "$work/fix.patch" --test $T
expect "mutate: a mutation that does not build" 3 0 "Nothing builds with the mutation" --mutate "$C:Other = 1=>BROKEN" --test $T
expect "mutate: red, then green" 0 2 "RED as expected: 2 of 3 failed" --mutate "$C:Limit = 5=>Limit = 6" --test $T
seen "mutate: the test runs on the mutated text" <<< $'Limit = 6;\nOther = 1;'
expect "mutate: two mutations of one file in one run" 0 2 "RED as expected: 2 of 3 failed" \
    --mutate "$C:Limit = 5=>Limit = 6" --mutate "$C:Other = 1=>Other = 2" --test $T
seen "mutate: both are in the text" <<< $'Limit = 6;\nOther = 2;'
expect "mutate: the second text overlaps the first" 2 0 "overlaps the OLD text of an earlier mutation" \
    --mutate "$C:Limit = 5=>Limit = 6" --mutate $C --old $'5;\nOther' --new $'5;\nAnother' --test $T
expect "mutate: the first mutation makes the second text ambiguous" 2 0 "occurs 2 times in $C once the mutations before it" \
    --mutate "$C:Limit = 5=>Other = 1" --mutate "$C:Other = 1=>Other = 2" --test $T
expect "mutate: refuses the control character it marks with" 2 0 "control character" \
    --mutate $C --old $'Limit\001' --new X --test $T

# Characters a pattern, a replacement or an escape would take for its own, CRLF, UTF-8, no newline at the end.
printf 'Limit = 5;\r\nA = "[a-z]*\\d?" + \xc3\xa9;\r\nEnd' > $C
expect "mutate: special characters in OLD and NEW" 0 2 "RED as expected: 2 of 3 failed" \
    --mutate "$C:Limit = 5=>Limit = 6" --mutate $C --old '"[a-z]*\d?" + ' --new '"&\1\n$x'"'"'" * ' --test $T
seen "mutate: they are in the text as they were given" < <(printf 'Limit = 6;\r\nA = "&\\1\\n$x'"'"'" * \xc3\xa9;\r\nEnd')

# A large service, and an OLD that begins with a character the file is full of: a search with the replacement of
# bash 3.2 does not end in it within the 30 s given here, and it is deaf to a TERM. The file is not mutated yet then, so the kill leaves nothing behind.
awk 'BEGIN { for (i = 0; i < 2000; i++) print "        var value" i " = await ComputeAsync(" i ", cancellationToken);"; print "Limit = 5;" }' > $C
cp "$C" "$BINARY"
"$BASH" "$script" --mutate "$C: = 5;=> = 6;" --test $T > "$work/large" 2>&1 &
pid=$!
waited=0
while kill -0 $pid 2>/dev/null && [ $waited -lt 30 ]; do sleep 1; waited=$((waited + 1)); done
if kill -9 $pid 2>/dev/null; then
    echo "FAILED: mutate: a file of $(($(wc -c < $C) / 1024)) KB takes more than 30 s"
    problems=$((problems + 1))
elif grep -q "RED as expected" "$work/large"; then
    echo "ok: mutate: a file of $(($(wc -c < $C) / 1024)) KB"
else
    echo "FAILED: mutate: a large file:"
    sed 's/^/    /' "$work/large"
    problems=$((problems + 1))
fi
wait $pid 2>/dev/null
git checkout -q -- $C

expect "each: both sides of one value, three runs" 0 3 "RED as expected: each of 2 mutation(s)" \
    --each --mutate "$C:Limit = 5=>Limit = 4" --mutate "$C:Limit = 5=>Limit = 6" --test $T
expect "each: the --old/--new form" 0 2 "RED as expected: each of 1 mutation(s)" \
    --each --mutate $C --old "Limit = 5" --new "Limit => 5" --test $T
expect "each: one still green" 1 3 "STILL GREEN  $C: \"Other = 1\"" \
    --each --mutate "$C:Other = 1=>Other = 2" --mutate "$C:Limit = 5=>Limit = 6" --test $T
expect "each: one does not build" 3 2 "NO BUILD" \
    --each --mutate "$C:Other = 1=>BROKEN" --mutate "$C:Limit = 5=>Limit = 6" --test $T
expect "each: a wrong text is refused before any run" 2 0 "occurs 0 times" \
    --each --mutate "$C:Limit = 5=>Limit = 6" --mutate "$C:Missing=>X" --test $T

expect "each: a mutation that changes nothing is refused before any run" 2 0 "as it is" \
    --each --mutate "$C:Limit = 5=>Limit = 6" --mutate "$C:Other = 1=>Other = 1" --test $T
expect "each: a mutated test file is refused before any run" 2 0 "product code only" \
    --each --mutate "$C:Limit = 5=>Limit = 6" --mutate "$T:Project=>Broken" --test $T
expect "each: a text that ends with the last newline" 0 2 "RED as expected: each of 1 mutation(s)" \
    --each --mutate $C --old $'Limit = 5;\nOther = 1;\n' --new $'Limit = 4;\n' --test $T
expect "each: --build reaches every state" 0 2 "RED as expected" \
    --each --mutate "$C:Limit = 5=>Limit = 6" --build common/Lib/Other.csproj --test $T
[ "$(grep -c '^build common/Lib/Other.csproj' "$CALLS")" -eq 3 ] || { echo "FAILED: --build was not built three times"; problems=$((problems + 1)); }
stale=1
expect "each: an interrupt puts the file back and says the binaries are stale" 130 2 "binaries may still hold a mutation" \
    --each --mutate "$C:Limit = 5=>Limit = 6" --test $T -- --filter-class Interrupt
stale=0

# A feature of several commits: the fix above, a new file, a test. Its base has moved on meanwhile.
git branch upstream HEAD^
echo 'New = 1;' > common/Lib/New.cs && git add . && git commit -qm "feature, part 2"
echo '// test' > common/Tests/T/Test.cs && git add . && git commit -qm "feature, tests"
git checkout -q upstream && echo 'Up = 1;' > common/Lib/Up.cs && git add . && git commit -qm "base moved" && git checkout -q -
expect "since: every commit of the feature is taken away in one run" 0 2 "RED as expected: 2 of 3 failed without the product changes since" --since upstream --test $T
expect "since: the feature's files only, not what the base got meanwhile" 0 2 "(2 file(s)); green with it" --since upstream --test $T
[ -f common/Lib/New.cs ] || { echo "FAILED: since: the new file is not put back"; problems=$((problems + 1)); }
expect "since: no product change" 2 0 "No product change to take away" --since HEAD --test $T
expect "since: not a commit" 2 0 "Not a commit: nosuch" --since nosuch --test $T
expect "since: refuses --commit" 2 0 "exclude each other" --since upstream --commit HEAD --test $T
expect "since: refuses a mutation" 2 0 "--mutate excludes" --since upstream --mutate "$C:Limit = 5=>Limit = 6" --test $T
expect "before: refuses --since" 2 0 "takes nothing away" --before --since upstream --test $T
echo 'Late = 1;' > common/Lib/Late.cs
expect "since: an uncommitted product change would stay in place, refused" 5 0 "common/Lib/Late.cs" --since upstream --test $T
rm common/Lib/Late.cs

[ -z "$(git status --porcelain)" ] || { echo "FAILED: the repository is left changed"; git status --short; problems=$((problems + 1)); }
[ "$problems" -eq 0 ] && echo "All passed." || { echo "$problems problem(s)."; exit 1; }
