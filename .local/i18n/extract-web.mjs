import { ru } from "../../apps/admin-web/src/i18n/ru.ts";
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
writeFileSync(process.argv[2], JSON.stringify(flat, null, 2), "utf8");
console.log("web keys:", Object.keys(flat).length);