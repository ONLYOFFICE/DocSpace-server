// Loaded before a script of the skill (NODE_OPTIONS=--import) to stop one of its writes half way, as a full
// disk or a killed process does. BREAK_AT: a part of the path the write goes to; a temporary file next to the
// target holds the name of the target. BREAK_HOW: "full" writes the first characters and throws ENOSPC,
// "kill" ends the process before the write, "edit" adds a line to the file BREAK_FILE after the write, as a
// save in an editor does, and a number makes that many renames to the path fail with EPERM (with BREAK_FILE,
// each of them adds a line to that file). BREAK_FROM: the write to the path it starts at, 1 by default.
// BREAK_READS: that many reads of the path fail with EBUSY after the first write to it. BREAK_RM: every
// removal of a file fails.

import fs from "node:fs";
import { syncBuiltinESMExports } from "node:module";

const write = fs.writeFileSync;
let left = Number(process.env.BREAK_FROM) || 1;
let written = false;
fs.writeFileSync = (path, data, ...rest) => {
  written ||= String(path).includes(process.env.BREAK_AT);
  if (!["full", "kill", "edit"].includes(process.env.BREAK_HOW) || !String(path).includes(process.env.BREAK_AT) || --left > 0) return write(path, data, ...rest);
  if (process.env.BREAK_HOW === "edit") {
    write(path, data, ...rest);
    return write(process.env.BREAK_FILE, "Saved by hand.\n", { flag: "a" });
  }
  if (process.env.BREAK_HOW === "kill") process.exit(9);
  write(path, String(data).slice(0, 10));
  throw Object.assign(new Error("ENOSPC: no space left on device, write"), { code: "ENOSPC" });
};

const rename = fs.renameSync;
let busy = Number(process.env.BREAK_HOW) || 0;
fs.renameSync = (from, to) => {
  if (String(to).includes(process.env.BREAK_AT) && busy-- > 0) {
    if (process.env.BREAK_FILE) write(process.env.BREAK_FILE, "Saved by hand.\n", { flag: "a" });
    throw Object.assign(new Error("EPERM: operation not permitted, rename"), { code: "EPERM" });
  }
  return rename(from, to);
};

const read = fs.readFileSync;
let reads = Number(process.env.BREAK_READS) || 0;
fs.readFileSync = (path, ...rest) => {
  if (written && String(path).includes(process.env.BREAK_AT) && reads-- > 0) throw Object.assign(new Error("EBUSY: resource busy or locked, open"), { code: "EBUSY" });
  return read(path, ...rest);
};
if (process.env.BREAK_RM)
  fs.rmSync = () => {
    throw new Error("EBUSY: the removal failed");
  };
syncBuiltinESMExports();
