"use client";

import "@/styles/globals.css";

/**
 * Last-resort boundary for errors in the root layout. It replaces the whole document, so it
 * renders its own <html>/<body> and must not depend on anything the root layout provides.
 */
export default function GlobalError({ error, retry }: { error: unknown; retry: () => void }) {
  const digest =
    error instanceof Error && "digest" in error && typeof error.digest === "string"
      ? error.digest
      : undefined;

  return (
    <html lang="en">
      <body className="min-h-dvh font-sans">
        <title>Something went wrong</title>
        <main className="flex min-h-dvh items-center justify-center p-6">
          <div role="alert" className="w-full max-w-md rounded-xl border bg-card p-8 text-center">
            <h1 className="text-xl font-semibold">Something went wrong</h1>
            <p className="mt-2 text-sm text-muted-foreground">
              The page could not be displayed. Please try again.
            </p>
            {digest ? (
              <p className="mt-3 text-xs text-muted-foreground">
                Reference: <code className="font-mono">{digest}</code>
              </p>
            ) : null}
            <div className="mt-6 flex justify-center gap-2">
              <button
                type="button"
                onClick={() => retry()}
                className="inline-flex h-9 items-center rounded-lg bg-primary px-4 text-sm font-medium text-primary-foreground hover:bg-primary/90 focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none"
              >
                Try again
              </button>
              {/* A full page load is intended here: the app shell itself failed. */}
              {/* eslint-disable-next-line @next/next/no-html-link-for-pages */}
              <a
                href="/"
                className="inline-flex h-9 items-center rounded-lg border px-4 text-sm font-medium hover:bg-muted"
              >
                Go to homepage
              </a>
            </div>
          </div>
        </main>
      </body>
    </html>
  );
}
