import type { Locator, Page } from "@playwright/test";

/**
 * Accessibility measurement helpers for the e2e specs (copied from the Roles & Permissions a11y spec,
 * S2.2d, so that spec stays unchanged): colors resolved in the page, text and focus-indicator
 * contrast, keyboard navigation and the theme switch.
 */

/** Color tools in the page: CSS colors (oklch included) are resolved through a 1×1 canvas. */
export async function installColorTools(page: Page) {
  await page.addInitScript(() => {
    type Rgba = [number, number, number, number];
    let context: CanvasRenderingContext2D | undefined;
    const cache = new Map<string, Rgba>();
    const rgba = (color: string): Rgba => {
      const known = cache.get(color);
      if (known) return known;
      if (!context) {
        const canvas = document.createElement("canvas");
        canvas.width = canvas.height = 1;
        context = canvas.getContext("2d", { willReadFrequently: true })!;
      }
      context.clearRect(0, 0, 1, 1);
      context.fillStyle = "#000";
      context.fillStyle = color;
      context.fillRect(0, 0, 1, 1);
      const [r, g, b, a] = context.getImageData(0, 0, 1, 1).data;
      const value: Rgba = [r!, g!, b!, a! / 255];
      cache.set(color, value);
      return value;
    };
    const over = (top: Rgba, bottom: Rgba): Rgba => [
      top[0] * top[3] + bottom[0] * (1 - top[3]),
      top[1] * top[3] + bottom[1] * (1 - top[3]),
      top[2] * top[3] + bottom[2] * (1 - top[3]),
      1,
    ];
    const luminance = ([r, g, b]: Rgba) => {
      const channel = (value: number) => {
        const v = value / 255;
        return v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4;
      };
      return 0.2126 * channel(r) + 0.7152 * channel(g) + 0.0722 * channel(b);
    };
    const contrast = (a: Rgba, b: Rgba) => {
      const [x, y] = [luminance(a), luminance(b)];
      return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05);
    };
    /** The opaque color behind an element: its own and its ancestors' backgrounds, composited. */
    const background = (element: Element | null): Rgba => {
      const layers: Rgba[] = [];
      for (let current = element; current; current = current.parentElement) {
        const color = rgba(getComputedStyle(current).backgroundColor);
        if (color[3] > 0) layers.push(color);
        if (color[3] >= 1) break;
      }
      return layers
        .reverse()
        .reduce<Rgba>((below, layer) => over(layer, below), [255, 255, 255, 1]);
    };
    const faded = (element: Element | null) => {
      for (let current = element; current; current = current.parentElement) {
        if (parseFloat(getComputedStyle(current).opacity) < 1) return true;
      }
      return false;
    };
    /** The contrast of an element's focus indicator (outline, or the widest ring shadow). */
    const focusContrast = (element: Element) => {
      const style = getComputedStyle(element);
      const behind = background(element.parentElement);
      const candidates: number[] = [];
      if (style.outlineStyle !== "none" && parseFloat(style.outlineWidth) >= 1) {
        candidates.push(contrast(over(rgba(style.outlineColor), behind), behind));
      }
      for (const shadow of style.boxShadow.split(/,(?![^(]*\))/)) {
        const match = /^\s*(.+?\))\s+(?:-?[\d.]+px\s+){3}([\d.]+)px/.exec(shadow);
        if (match && parseFloat(match[2]!) >= 2) {
          candidates.push(contrast(over(rgba(match[1]!), behind), behind));
        }
      }
      return candidates.length ? Math.max(...candidates) : 0;
    };
    /** Every rendered text in `root` with its contrast and the WCAG AA minimum for its size. */
    const textContrasts = (root: Element) => {
      const results: { text: string; ratio: number; needed: number }[] = [];
      const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
      for (let node = walker.nextNode(); node; node = walker.nextNode()) {
        const element = node.parentElement;
        const text = node.textContent?.trim();
        if (!element || !text) continue;
        if (element.closest(".sr-only, [aria-hidden='true'], [disabled], [data-disabled]"))
          continue;
        if (faded(element) || element.getBoundingClientRect().width === 0) continue;
        const style = getComputedStyle(element);
        const behind = background(element);
        const size = parseFloat(style.fontSize);
        const large = size >= 24 || (size >= 18.66 && parseInt(style.fontWeight, 10) >= 700);
        results.push({
          text: text.slice(0, 40),
          ratio: contrast(over(rgba(style.color), behind), behind),
          needed: large ? 3 : 4.5,
        });
      }
      return results;
    };
    Object.assign(window, { __a11y: { focusContrast, textContrasts } });
  });
}

export type A11yTools = {
  focusContrast: (element: Element) => number;
  textContrasts: (root: Element) => { text: string; ratio: number; needed: number }[];
};
export const focusContrast = (locator: Locator) =>
  locator.evaluate((element) =>
    (window as unknown as { __a11y: A11yTools }).__a11y.focusContrast(element),
  );

export async function tabTo(page: Page, locator: Locator) {
  for (let index = 0; index < 120; index++) {
    if (await locator.evaluate((element) => element === document.activeElement)) return;
    await page.keyboard.press("Tab");
  }
  throw new Error("not reachable with the keyboard");
}

export const setTheme = (page: Page, theme: "light" | "dark") =>
  page.evaluate(
    (dark) => document.documentElement.classList.toggle("dark", dark),
    theme === "dark",
  );
