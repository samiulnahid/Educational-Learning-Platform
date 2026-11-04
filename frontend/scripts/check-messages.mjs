// `npm run i18n:check`: verifies the interface message catalogs in messages/<locale>/<namespace>.json.
//
// Fails when:
// - a namespace file exists for one language but not the other;
// - a key exists in one language but not the other (or a value is empty / not a string);
// - a number/date/time argument does not use a named format from src/i18n/formats.ts
//   (`{count, number}` would print Bengali digits for bn; `{count, number, integer}` keeps 0–9).

import { readdir, readFile } from "node:fs/promises";
import { fileURLToPath } from "node:url";

const LOCALES = ["bn", "en"];
const NAMED_FORMATS = {
  number: ["integer", "decimal", "percent"],
  date: ["short", "long"],
  time: ["time"],
};

const messagesDir = fileURLToPath(new URL("../messages/", import.meta.url));
const problems = [];

function flatten(value, prefix = "") {
  if (typeof value !== "object" || value === null || Array.isArray(value)) {
    return [[prefix, value]];
  }
  return Object.entries(value).flatMap(([key, child]) =>
    flatten(child, prefix ? `${prefix}.${key}` : key),
  );
}

function checkFormats(file, key, text) {
  for (const match of text.matchAll(
    /\{\s*\w+\s*,\s*(number|date|time)\s*(?:,\s*([\w-]+)\s*)?\}/g,
  )) {
    const [, type, style] = match;
    if (!style || !NAMED_FORMATS[type].includes(style)) {
      problems.push(
        `${file} "${key}": use a named ${type} format (${NAMED_FORMATS[type].join(", ")}) in "${match[0]}"`,
      );
    }
  }
}

const catalogs = {};
for (const locale of LOCALES) {
  const files = (await readdir(`${messagesDir}${locale}`)).filter((name) => name.endsWith(".json"));
  catalogs[locale] = {};
  for (const name of files) {
    const json = JSON.parse(await readFile(`${messagesDir}${locale}/${name}`, "utf8"));
    catalogs[locale][name] = new Map(flatten(json));
  }
}

const namespaces = new Set(LOCALES.flatMap((locale) => Object.keys(catalogs[locale])));
for (const namespace of namespaces) {
  for (const locale of LOCALES) {
    if (!catalogs[locale][namespace]) problems.push(`messages/${locale}/${namespace} is missing`);
  }
  const keys = new Set(
    LOCALES.flatMap((locale) => [...(catalogs[locale][namespace]?.keys() ?? [])]),
  );
  for (const key of keys) {
    for (const locale of LOCALES) {
      const entries = catalogs[locale][namespace];
      if (!entries) continue;
      const file = `messages/${locale}/${namespace}`;
      if (!entries.has(key)) {
        problems.push(`${file}: missing key "${key}"`);
        continue;
      }
      const value = entries.get(key);
      if (typeof value !== "string" || value.trim() === "") {
        problems.push(`${file}: "${key}" must be a non-empty string`);
        continue;
      }
      checkFormats(file, key, value);
    }
  }
}

if (problems.length > 0) {
  console.error(`i18n:check found ${problems.length} problem(s):\n- ${problems.join("\n- ")}`);
  process.exit(1);
}

const total = [...namespaces].reduce((sum, ns) => sum + (catalogs.en[ns]?.size ?? 0), 0);
console.log(
  `i18n:check OK: ${namespaces.size} namespace(s), ${total} keys, identical in ${LOCALES.join(" and ")}.`,
);
