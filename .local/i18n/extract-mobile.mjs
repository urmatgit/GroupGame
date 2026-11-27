import { ru } from "../../apps/mobile/src/i18n/ru.ts";
import { writeFileSync } from "node:fs";
function flatten(obj, prefix = "", out = {}) {
  for (const [key, value] of Object.entries(obj)) {
    const path = prefix ? `${prefix}.${key}` : key;
    if (value && typeof value === "object" && !Array.isArray(value)) flatten(value, path, out);
    else out[path] = value;
  }
  return out;
}
const flat = flatten(ru);
const strings = {};
const functions = {};
for (const [k, v] of Object.entries(flat)) {
  if (typeof v === "function") functions[k] = String(v);
  else strings[k] = v;
}
writeFileSync(process.argv[2], JSON.stringify(strings, null, 2), "utf8");
writeFileSync(process.argv[3], JSON.stringify(functions, null, 2), "utf8");
console.log("mobile string keys:", Object.keys(strings).length, "function keys:", Object.keys(functions).length);