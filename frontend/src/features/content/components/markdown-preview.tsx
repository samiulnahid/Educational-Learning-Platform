import type { ComponentPropsWithoutRef } from "react";
import Markdown, { type Components } from "react-markdown";

/**
 * The only renderer of TextNote Markdown (C0 decision C4). Authors' text is untrusted input, so the
 * configuration is fixed and deliberately small:
 *
 * - `skipHtml`: raw HTML in the Markdown is dropped, never rendered (no raw-HTML plugin).
 * - Only the elements in {@link ALLOWED_ELEMENTS}; anything else (images included) is removed and its
 *   text kept (`unwrapDisallowed`). No GFM plugin is installed: no tables or autolinks.
 * - URLs pass {@link safeUrl}: only absolute `http:`, `https:` and `mailto:` links survive; every other
 *   scheme (`javascript:`, `data:`, `vbscript:` …) and every relative URL loses its `href`.
 * - Links get `rel="noopener noreferrer nofollow"` and never a `target`.
 *
 * react-markdown builds React elements (no raw-HTML injection API is used), so React escapes all text.
 */
export const ALLOWED_ELEMENTS = [
  "p",
  "h1",
  "h2",
  "h3",
  "h4",
  "h5",
  "h6",
  "strong",
  "em",
  "ul",
  "ol",
  "li",
  "blockquote",
  "code",
  "pre",
  "a",
  "br",
  "hr",
] as const;

const SAFE_PROTOCOLS = new Set(["http:", "https:", "mailto:"]);

/** The URL when it is absolute with an allowed scheme; otherwise `null` (the attribute is dropped). */
export function safeUrl(url: string): string | null {
  try {
    const parsed = new URL(url.trim());
    return SAFE_PROTOCOLS.has(parsed.protocol) ? parsed.href : null;
  } catch {
    return null;
  }
}

function SafeLink({ href, children }: ComponentPropsWithoutRef<"a">) {
  const safe = typeof href === "string" ? safeUrl(href) : null;
  if (!safe) return <span>{children}</span>;
  return (
    <a
      href={safe}
      rel="noopener noreferrer nofollow"
      className="text-primary underline underline-offset-2"
    >
      {children}
    </a>
  );
}

/**
 * Markdown headings sit below the page's own outline (the page `h1`, a section `h2`, a version `h3`), so
 * `#` renders as `h4`, `##` as `h5` and deeper levels as `h6`: author text never adds a second page title.
 */
function H4({ children }: ComponentPropsWithoutRef<"h1">) {
  return <h4 className="font-semibold">{children}</h4>;
}

function H5({ children }: ComponentPropsWithoutRef<"h2">) {
  return <h5 className="font-semibold">{children}</h5>;
}

function H6({ children }: ComponentPropsWithoutRef<"h3">) {
  return <h6 className="font-semibold">{children}</h6>;
}

const components: Components = {
  a: SafeLink,
  h1: H4,
  h2: H5,
  h3: H6,
  h4: H6,
  h5: H6,
  h6: H6,
};

export function MarkdownPreview({ markdown, lang }: { markdown: string; lang?: string }) {
  return (
    <div
      lang={lang}
      data-testid="markdown-preview"
      className="grid gap-3 text-sm leading-relaxed break-words [&_blockquote]:border-l-4 [&_blockquote]:pl-3 [&_blockquote]:text-muted-foreground [&_code]:rounded [&_code]:bg-muted [&_code]:px-1 [&_h1]:text-xl [&_h1]:font-semibold [&_h2]:text-lg [&_h2]:font-semibold [&_h3]:font-semibold [&_h4]:font-semibold [&_ol]:list-decimal [&_ol]:pl-6 [&_pre]:overflow-x-auto [&_pre]:rounded [&_pre]:bg-muted [&_pre]:p-3 [&_ul]:list-disc [&_ul]:pl-6"
    >
      <Markdown
        skipHtml
        allowedElements={[...ALLOWED_ELEMENTS]}
        unwrapDisallowed
        urlTransform={(url) => safeUrl(url)}
        components={components}
      >
        {markdown}
      </Markdown>
    </div>
  );
}
