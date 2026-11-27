import { ru } from "../apps/admin-web/src/i18n/ru.ts";
function flatten(obj, prefix = "") {
  const out = {};
  for (const [key, value] of Object.entries(obj)) {
    const path = prefix ? `${prefix}.${key}` : key;
    if (value && typeof value === "object" && !Array.isArray(value)) Object.assign(out, flatten(value, path));
    else out[path] = value;
  }
  return out;
}
const flat = flatten(ru);
console.log(JSON.stringify({ count: Object.keys(flat).length }));
console.log(JSON.stringify(Object.keys(flat)));