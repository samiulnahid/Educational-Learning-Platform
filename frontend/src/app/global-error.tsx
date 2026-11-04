"use client";

import bnCommon from "../../messages/bn/common.json";
import enCommon from "../../messages/en/common.json";
import "@/styles/globals.css";

const bn = bnCommon.globalError;
const en = enCommon.globalError;
const documentTitle = `${bn.title} · ${en.title}`;

/**
 * Last-resort boundary for errors in the root layout. It replaces the whole document, so it
 * renders its own <html>/<body> and must not depend on anything the root layout provides — including
 * next-intl. The request language is unknown here, so it shows both languages, read directly from
 * the message catalogs, each block marked with its own `lang`.
 */
export default function GlobalError({ error, retry }: { error: unknown; retry: () => void }) {
  const digest =
    error instanceof Error && "digest" in error && typeof error.digest === "string"
      ? error.digest
      : undefined;

  return (
    <html lang="bn">
      <body className="min-h-dvh font-sans">
        <title>{documentTitle}</title>
        <main className="flex min-h-dvh items-center justify-center p-6">
          <div role="alert" className="w-full max-w-md rounded-xl border bg-card p-8 text-center">
            <h1 className="text-xl font-semibold">
              {bn.title}
              <span lang="en" className="mt-1 block text-base font-medium text-muted-foreground">
                {en.title}
              </span>
            </h1>
            <p className="mt-2 text-sm text-muted-foreground">{bn.message}</p>
            <p lang="en" className="mt-1 text-sm text-muted-foreground">
              {en.message}
            </p>
            {digest ? (
              <p className="mt-3 text-xs text-muted-foreground">
                {bn.reference} / <span lang="en">{en.reference}</span>:{" "}
                <code translate="no" className="font-mono">
                  {digest}
                </code>
              </p>
            ) : null}
            <div className="mt-6 flex justify-center gap-2">
              <button
                type="button"
                onClick={() => retry()}
                className="inline-flex h-9 items-center rounded-lg bg-primary px-4 text-sm font-medium text-primary-foreground hover:bg-primary/90 focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none"
              >
                {bn.tryAgain} · <span lang="en">{en.tryAgain}</span>
              </button>
              {/* A full page load is intended here: the app shell itself failed. */}
              {/* eslint-disable-next-line @next/next/no-html-link-for-pages */}
              <a
                href="/"
                className="inline-flex h-9 items-center rounded-lg border px-4 text-sm font-medium hover:bg-muted"
              >
                {bn.home} · <span lang="en">{en.home}</span>
              </a>
            </div>
          </div>
        </main>
      </body>
    </html>
  );
}
