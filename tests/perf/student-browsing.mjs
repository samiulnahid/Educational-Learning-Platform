// C.1b measurement driver for Student academic browsing (Node 20+, built-in modules only; no dependency).
// DISPOSABLE STACKS ONLY: fake accounts, a throwaway database seeded with student-browsing-seed.sql. See README.md.
//
//   node tests/perf/student-browsing.mjs --api http://localhost:15081 --accounts accounts.json --label A1 \
//        [--requests 2000] [--concurrency 8] [--warmup 200] [--writes 0] [--out results.json]
//
// accounts.json: { "superAdmin": { email, password, totpSecret, lastTotpStep }, "students": [{ email, password }] }
// The Students must have approved classes among Classes 6–9 (the seeded tree). Prints secrets never.
//
// Each iteration (round robin over the Students, alternating bn and en) requests: classes, a class's subjects, a
// subject, its chapters, a chapter, and the topics of three chapters, always with page 1 and pageSize 20 (the
// frontend's). The items are chosen with a fixed-seed generator, so every run requests the same sequence. The first
// --warmup requests are measured but discarded. --writes N also measures N admin translation saves (the write path
// that rotates the cache generation), signed in as the SuperAdmin with its second step.

import { createHmac } from "node:crypto";
import { readFileSync, writeFileSync } from "node:fs";
import { performance } from "node:perf_hooks";

const args = Object.fromEntries(
  process.argv.slice(2).reduce((pairs, value, index, all) => {
    if (value.startsWith("--")) pairs.push([value.slice(2), all[index + 1]]);
    return pairs;
  }, []),
);
const api = args.api;
const accountsFile = args.accounts;
const label = args.label ?? "run";
const total = Number(args.requests ?? 2000);
const concurrency = Number(args.concurrency ?? 8);
const warmup = Number(args.warmup ?? 200);
const writes = Number(args.writes ?? 0);
const origin = args.origin ?? "http://localhost:15400";
if (!api || !accountsFile) {
  console.error("Usage: --api <url> --accounts <file> [--label] [--requests] [--concurrency] [--warmup] [--writes] [--out]");
  process.exit(2);
}
const accounts = JSON.parse(readFileSync(accountsFile, "utf8"));

// ---- HTTP client with a cookie jar and the anti-forgery token -------------------------------------------------

class Client {
  jar = new Map();
  csrf = undefined;
  async send(method, path, body, language = "en") {
    const headers = { Origin: origin, Accept: "application/json", "Accept-Language": language };
    if (this.jar.size) headers.Cookie = [...this.jar].map(([k, v]) => `${k}=${v}`).join("; ");
    if (method !== "GET") {
      headers["X-CSRF-TOKEN"] = this.csrf;
      headers["Content-Type"] = "application/json";
    }
    const response = await fetch(`${api}${path}`, {
      method,
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
    });
    for (const cookie of response.headers.getSetCookie()) {
      const [pair] = cookie.split(";");
      const at = pair.indexOf("=");
      const name = pair.slice(0, at);
      const value = pair.slice(at + 1);
      if (value === "" || /max-age=0|expires=thu, 01 jan 1970/i.test(cookie)) this.jar.delete(name);
      else this.jar.set(name, value);
    }
    const text = await response.text();
    return { status: response.status, json: text ? JSON.parse(text) : undefined };
  }
  async refreshCsrf() {
    const { status, json } = await this.send("GET", "/api/v1/auth/csrf");
    if (status !== 200) throw new Error(`csrf ${status}`);
    this.csrf = json.token;
  }
}

function base32(secret) {
  const alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
  let bits = "";
  for (const ch of secret.replace(/=+$/, "").toUpperCase()) bits += alphabet.indexOf(ch).toString(2).padStart(5, "0");
  const bytes = [];
  for (let i = 0; i + 8 <= bits.length; i += 8) bytes.push(parseInt(bits.slice(i, i + 8), 2));
  return Buffer.from(bytes);
}
function totpAt(secret, step) {
  const counter = Buffer.alloc(8);
  counter.writeBigUInt64BE(BigInt(step));
  const hmac = createHmac("sha1", base32(secret)).update(counter).digest();
  const offset = hmac[hmac.length - 1] & 0xf;
  return String((hmac.readUInt32BE(offset) & 0x7fffffff) % 1_000_000).padStart(6, "0");
}
async function nextCode() {
  // Every time step is used once, also across runs (the API refuses replays).
  for (;;) {
    const data = JSON.parse(readFileSync(accountsFile, "utf8"));
    const now = Math.floor(Date.now() / 30_000);
    const step = Math.max(now, (data.superAdmin.lastTotpStep ?? 0) + 1);
    if (step <= now + 1) {
      data.superAdmin.lastTotpStep = step;
      writeFileSync(accountsFile, JSON.stringify(data, null, 2));
      return totpAt(data.superAdmin.totpSecret, step);
    }
    await new Promise((resolve) => setTimeout(resolve, 1_000));
  }
}

async function signIn(account, { twoFactor = false } = {}) {
  const client = new Client();
  await client.refreshCsrf();
  const login = await client.send("POST", "/api/v1/auth/login", { email: account.email, password: account.password });
  if (twoFactor) {
    if (login.status !== 202) throw new Error(`login ${login.status}`);
    const verify = await client.send("POST", "/api/v1/auth/2fa/verify", { code: await nextCode() });
    if (verify.status !== 200) throw new Error(`2fa ${verify.status}`);
  } else if (login.status !== 200) {
    throw new Error(`login ${login.status} ${login.json?.code ?? ""}`);
  }
  await client.refreshCsrf();
  return client;
}

// ---- Deterministic choice and percentiles ------------------------------------------------------------------------

let seed = 20261128;
const random = () => {
  seed = (seed * 1103515245 + 12345) & 0x7fffffff;
  return seed / 0x7fffffff;
};
const pick = (items) => items[Math.floor(random() * items.length)];

function percentile(sorted, p) {
  if (sorted.length === 0) return null;
  const index = Math.min(sorted.length - 1, Math.ceil((p / 100) * sorted.length) - 1);
  return Math.round(sorted[Math.max(0, index)] * 100) / 100;
}
function summarize(samples) {
  const byEndpoint = {};
  for (const { endpoint, ms } of samples) (byEndpoint[endpoint] ??= []).push(ms);
  return Object.fromEntries(
    Object.entries(byEndpoint).map(([endpoint, values]) => {
      const sorted = [...values].sort((a, b) => a - b);
      return [
        endpoint,
        {
          n: sorted.length,
          p50: percentile(sorted, 50),
          p95: percentile(sorted, 95),
          p99: percentile(sorted, 99),
          mean: Math.round((sorted.reduce((sum, value) => sum + value, 0) / sorted.length) * 100) / 100,
        },
      ];
    }),
  );
}

// ---- Run ---------------------------------------------------------------------------------------------------------

const PAGE = "page=1&pageSize=20";
const students = [];
for (const account of accounts.students) students.push(await signIn(account));

// Discover each Student's reachable items through the API itself (nothing is read from the database).
const pools = [];
for (const client of students) {
  const classes = (await client.send("GET", `/api/v1/me/academic/classes?${PAGE}`)).json.items;
  const subjects = [];
  for (const schoolClass of classes) {
    const page = await client.send("GET", `/api/v1/me/academic/classes/${schoolClass.id}/subjects?${PAGE}`);
    for (const subject of page.json.items) subjects.push({ classId: schoolClass.id, id: subject.id });
  }
  const chapters = {};
  for (const subject of subjects) {
    const page = await client.send("GET", `/api/v1/me/academic/subjects/${subject.id}/chapters?${PAGE}`);
    chapters[subject.id] = page.json.items.map((chapter) => chapter.id);
  }
  if (subjects.length === 0) throw new Error("a Student has no visible subjects: check the seed and the class access");
  pools.push({ client, subjects, chapters });
}

const plan = [];
for (let iteration = 0; plan.length < total + warmup; iteration++) {
  const pool = pools[iteration % pools.length];
  const language = iteration % 2 === 0 ? "bn" : "en";
  const subject = pick(pool.subjects);
  const chapterIds = pool.chapters[subject.id];
  const steps = [
    ["classes", "/api/v1/me/academic/classes?" + PAGE],
    ["subjects", `/api/v1/me/academic/classes/${subject.classId}/subjects?${PAGE}`],
    ["subject", `/api/v1/me/academic/subjects/${subject.id}`],
    ["chapters", `/api/v1/me/academic/subjects/${subject.id}/chapters?${PAGE}`],
    ["chapter", `/api/v1/me/academic/chapters/${pick(chapterIds)}`],
    ["topics", `/api/v1/me/academic/chapters/${pick(chapterIds)}/topics?${PAGE}`],
    ["topics", `/api/v1/me/academic/chapters/${pick(chapterIds)}/topics?${PAGE}`],
    ["topics", `/api/v1/me/academic/chapters/${pick(chapterIds)}/topics?${PAGE}`],
  ];
  for (const [endpoint, path] of steps) plan.push({ client: pool.client, endpoint, path, language });
}

const samples = [];
let errors = 0;
let next = 0;
const started = performance.now();
await Promise.all(
  Array.from({ length: concurrency }, async () => {
    while (next < plan.length) {
      const index = next++;
      const { client, endpoint, path, language } = plan[index];
      const at = performance.now();
      const { status } = await client.send("GET", path, undefined, language);
      const ms = performance.now() - at;
      if (status !== 200) errors++;
      if (index >= warmup) samples.push({ endpoint, ms });
    }
  }),
);
const elapsedSeconds = (performance.now() - started) / 1000;

const writeSamples = [];
if (writes > 0) {
  const admin = await signIn(accounts.superAdmin, { twoFactor: true });
  const subjectId = pools[0].subjects[0].id;
  for (let i = 0; i < writes; i++) {
    const detail = (await admin.send("GET", `/api/v1/academic/subjects/${subjectId}`)).json;
    const en = detail.translations.find((translation) => translation.languageCode === "en");
    const at = performance.now();
    const saved = await admin.send("PUT", `/api/v1/academic/subjects/${subjectId}/translations/en`, {
      name: `Subject 1 (${label} ${i % 2})`,
      description: null,
      version: en?.version ?? null,
    });
    writeSamples.push({ endpoint: "write:subject-translation", ms: performance.now() - at });
    if (saved.status !== 200) errors++;
  }
}

const result = {
  label,
  requests: samples.length,
  warmupDiscarded: warmup,
  concurrency,
  errors,
  throughputPerSecond: Math.round(((samples.length + warmup) / elapsedSeconds) * 10) / 10,
  endpoints: summarize(samples),
  writes: summarize(writeSamples),
};
console.log(JSON.stringify(result, null, 2));
if (args.out) writeFileSync(args.out, JSON.stringify(result, null, 2));
