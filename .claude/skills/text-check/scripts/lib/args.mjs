// Command-line parsing shared by the scripts: positional arguments and --key=value flags.
// A flag that needs a value and has none is a usage error (exit code 2), as in naturalness.mjs; so is
// one with an empty value (--only=), which would otherwise read as a flag that was not given.

export function parseArgs(argv, valued, booleans = []) {
  const positional = [];
  const flags = {};
  for (const a of argv) {
    if (!a.startsWith("--")) {
      positional.push(a);
      continue;
    }
    const [k, ...v] = a.slice(2).split("=");
    flags[k] = v.length ? v.join("=") : true;
  }
  for (const k of valued) {
    if (flags[k] === true || (typeof flags[k] === "string" && !flags[k].trim())) usage(`--${k} needs a value: --${k}=<value>`);
  }
  for (const k of Object.keys(flags)) {
    if (!valued.includes(k) && !booleans.includes(k)) usage(`unknown flag --${k}`);
  }
  return { positional, flags };
}

export function usage(message) {
  console.error(message);
  process.exit(2);
}
