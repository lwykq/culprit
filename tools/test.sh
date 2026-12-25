#!/bin/sh
# Builds, then runs the parts of the tests at the same time. "build test" does the same one after the other.
cd "$(dirname "$0")/.." || exit 1
MSYS2_ARG_CONV_EXCL='*' cmd /c '.\build.cmd test none' | grep -v "^All 0"
for part in ${@:-judge names store shots}; do ( out/Tests.exe $part > out/$part.txt 2>&1; echo "$part: $(tail -1 out/$part.txt)"; grep WRONG out/$part.txt ) & done
wait
