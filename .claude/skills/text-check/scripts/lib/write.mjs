// Writes a file as a whole: the text goes to a temporary file in the same folder, which then takes the
// file's name. A run that is cut short, or a full disk, leaves the old file as it was; a killed run can also
// leave the temporary file (.<name>.<process id>.<random part>.tmp), which may be deleted.
//
// With `expected`, the bytes the caller read, a file that holds others now is left as it is: someone saved
// it since. The bytes are compared right before each try to rename, so only a save in the moment between the
// two can still be lost.
//
// A link keeps pointing to its file, a read-only file is refused, and the permission bits stay. Not kept,
// since the name gets a new file: other hard links to the old one, its owner, and access rights set on the
// file itself on Windows (the new one takes those of its folder).

import { randomBytes } from "node:crypto";
import { accessSync, chmodSync, constants, existsSync, readFileSync, realpathSync, renameSync, rmSync, statSync, writeFileSync } from "node:fs";
import { basename, dirname, join } from "node:path";

// On Windows a file that another program has open for a moment (an editor, a virus scanner) cannot be replaced or read.
const BUSY = new Set(["EPERM", "EACCES", "EBUSY"]);
const TRIES = 10;
const PAUSE_MS = 50;

export function writeWhole(path, text, expected) {
  const old = existsSync(path);
  const file = old ? realpathSync.native(path) : path;
  if (old) accessSync(file, constants.W_OK);
  const temporary = join(dirname(file), `.${basename(file)}.${process.pid}.${randomBytes(4).toString("hex")}.tmp`);
  try {
    // flush: the text is on the disk before the name points to it
    writeFileSync(temporary, text, { flush: true });
    if (old) chmodSync(temporary, statSync(file).mode);
    for (let left = TRIES; ; left--) {
      try {
        if (expected && !readFileSync(file).equals(expected)) throw new Error("the file changed during the run");
        renameSync(temporary, file);
        return;
      } catch (err) {
        if (left <= 1 || !BUSY.has(err.code)) throw err;
        Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, PAUSE_MS);
      }
    }
  } catch (err) {
    try {
      rmSync(temporary, { force: true });
    } catch {
      // the temporary file stays, as after a killed run; the first error is the one to report
    }
    throw err;
  }
}
