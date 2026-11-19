import { expect, test, type Locator, type Page } from "@playwright/test";

import { catalogs, LOCALES, type Locale } from "./support/i18n";
import { card, expectCardsLoaded, GROUPS, label, openAsSuperAdmin, putPath } from "./support/roles";
import { injectFault, newWorld, setRolePermissions, type Role } from "./support/stub";

/**
 * Admin › Roles & Permissions accessibility and layout (S2.2d, WCAG 2.2 AA target), against the
 * TEST-ONLY stub API: focus indicator and text contrast (measured from the rendered colors, light
 * and dark), focus not hidden by the sticky top bar, focus rings not clipped, target size, names,
 * descriptions and announcements, reduced motion, and the layout at 360–1280 px in both languages.
 */

const box = (page: Page, locale: Locale, role: Role, code: string) =>
  card(page, locale, role).getByRole("checkbox", { name: label(locale, code), exact: true });
const button = (page: Page, locale: Locale, role: Role, name: "save" | "reset") =>
  card(page, locale, role).getByRole("button", {
    name: catalogs[locale].roles.form[name],
    exact: true,
  });

/** Color tools in the page: CSS colors (oklch included) are resolved through a 1×1 canvas. */
async function installColorTools(page: Page) {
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

type A11yTools = {
  focusContrast: (element: Element) => number;
  textContrasts: (root: Element) => { text: string; ratio: number; needed: number }[];
};
const focusContrast = (locator: Locator) =>
  locator.evaluate((element) =>
    (window as unknown as { __a11y: A11yTools }).__a11y.focusContrast(element),
  );

async function tabTo(page: Page, locator: Locator) {
  for (let index = 0; index < 120; index++) {
    if (await locator.evaluate((element) => element === document.activeElement)) return;
    await page.keyboard.press("Tab");
  }
  throw new Error("not reachable with the keyboard");
}

const setTheme = (page: Page, theme: "light" | "dark") =>
  page.evaluate(
    (dark) => document.documentElement.classList.toggle("dark", dark),
    theme === "dark",
  );

// ---- Contrast (WCAG 1.4.3, 1.4.11) -------------------------------------------------------------

for (const theme of ["light", "dark"] as const) {
  test(`focus indicators reach 3:1 against the card (${theme})`, async ({ page }) => {
    await page.emulateMedia({ reducedMotion: "reduce" }); // colors without transitions
    await installColorTools(page);
    await openAsSuperAdmin(page, "en");
    await expectCardsLoaded(page, "en");
    await setTheme(page, theme);

    const checkbox = box(page, "en", "Marketing", "marketing.manage");
    await tabTo(page, checkbox);
    expect(await focusContrast(checkbox)).toBeGreaterThanOrEqual(3);

    await page.keyboard.press("Space"); // a change, so Save and Reset become focusable
    for (const name of ["save", "reset"] as const) {
      const target = button(page, "en", "Marketing", name);
      await tabTo(page, target);
      expect(await focusContrast(target), name).toBeGreaterThanOrEqual(3);
    }
  });

  for (const locale of LOCALES) {
    test(`every text reaches the AA contrast minimum (${theme}, ${locale})`, async ({ page }) => {
      const world = newWorld();
      await setRolePermissions(world, "AcademicAdmin", ["users.read"]);
      await injectFault(world, {
        method: "PUT",
        path: putPath("AcademicAdmin"),
        action: "respond",
        status: 422,
        code: "identity.role.permission_not_delegable",
        body: {
          status: 422,
          code: "identity.role.permission_not_delegable",
          title: "x",
          detail: "Detail",
        },
      });
      await page.emulateMedia({ reducedMotion: "reduce" }); // colors without transitions
      await installColorTools(page);
      await openAsSuperAdmin(page, locale, world);
      await expectCardsLoaded(page, locale);
      await box(page, locale, "Marketing", "marketing.manage").check(); // summary
      await box(page, locale, "AcademicAdmin", "users.manage-status").check();
      await button(page, locale, "AcademicAdmin", "save").click(); // error alert
      await expect(card(page, locale, "AcademicAdmin").getByRole("alert")).toBeVisible();
      await page.mouse.move(0, 0); // no hover state
      await setTheme(page, theme);

      const results = await page
        .locator("main")
        .evaluate((main) =>
          (window as unknown as { __a11y: A11yTools }).__a11y.textContrasts(main),
        );
      expect(results.length).toBeGreaterThan(50);
      expect(results.filter((result) => result.ratio < result.needed)).toEqual([]);
    });
  }
}

// ---- Focus not obscured, not clipped (WCAG 2.4.7, 2.4.11) --------------------------------------

for (const [width, height] of [
  [390, 640],
  [1280, 720],
] as const) {
  test(`focused controls are never hidden by the top bar or clipped (${width} px)`, async ({
    page,
  }) => {
    test.slow();
    await page.setViewportSize({ width, height });
    const world = newWorld();
    await setRolePermissions(world, "Marketing", []);
    await openAsSuperAdmin(page, "en", world);
    await expectCardsLoaded(page, "en");
    await box(page, "en", "AcademicAdmin", "users.read").check(); // Save/Reset enabled there
    await box(page, "en", "Marketing", "marketing.manage").check();

    const check = () =>
      page.evaluate(async () => {
        // The page scrolls smoothly: measure once scrolling has settled.
        let last = -1;
        for (let still = 0; still < 3;) {
          await new Promise(requestAnimationFrame);
          still = scrollY === last ? still + 1 : 0;
          last = scrollY;
        }
        const focused = document.activeElement;
        if (!focused || !document.querySelector("main")?.contains(focused)) return null;
        const rect = focused.getBoundingClientRect();
        const header = document.querySelector("header.sticky")?.getBoundingClientRect();
        const ring = 3;
        const clipped = [];
        for (let parent = focused.parentElement; parent; parent = parent.parentElement) {
          const style = getComputedStyle(parent);
          if (!/(hidden|clip|auto|scroll)/.test(style.overflowX + style.overflowY)) continue;
          if (parent === document.body || parent === document.documentElement) continue;
          const box = parent.getBoundingClientRect();
          if (
            rect.left - ring < box.left - 0.5 ||
            rect.right + ring > box.right + 0.5 ||
            rect.top - ring < box.top - 0.5 ||
            rect.bottom + ring > box.bottom + 0.5
          ) {
            clipped.push(parent.getAttribute("data-slot") ?? parent.tagName);
          }
        }
        return {
          name: `${focused.getAttribute("role") ?? focused.tagName}:${focused.textContent?.trim().slice(0, 30) ?? ""}`,
          hidden:
            (header ? rect.top < header.bottom - 0.5 : false) || rect.bottom > innerHeight + 0.5,
          clipped,
        };
      });

    const problems: unknown[] = [];
    let visited = 0;
    for (const key of ["Tab", "Shift+Tab"]) {
      for (let index = 0; index < 45; index++) {
        await page.keyboard.press(key);
        const result = await check();
        if (!result) continue;
        visited++;
        if (result.hidden || result.clipped.length) problems.push({ key, ...result });
      }
    }
    expect(visited).toBeGreaterThan(20);
    expect(problems).toEqual([]);
  });
}

// ---- Target size (WCAG 2.5.8) ------------------------------------------------------------------

test("every enabled checkbox has a target of at least 24 × 24 px", async ({ page }) => {
  await openAsSuperAdmin(page, "en");
  await expectCardsLoaded(page, "en");
  const small = await page.locator("main [role='checkbox']:not([disabled])").evaluateAll((boxes) =>
    boxes
      .filter((element) => {
        element.scrollIntoView({ block: "center", behavior: "instant" });
        const { left, top, width, height } = element.getBoundingClientRect();
        const [x, y] = [left + width / 2, top + height / 2];
        return ![
          [x - 11, y],
          [x + 11, y],
          [x, y - 11],
          [x, y + 11],
        ].every(([px, py]) => {
          const hit = document.elementFromPoint(px!, py!);
          return (
            hit === element ||
            (hit?.closest("label") as HTMLLabelElement | null)?.htmlFor === element.id
          );
        });
      })
      .map((element) => element.id),
  );
  expect(small).toEqual([]);
});

// ---- Names, descriptions, announcements (WCAG 1.3.1, 4.1.2, 4.1.3) -----------------------------

for (const locale of LOCALES) {
  test(`names, groups and descriptions are exposed (${locale})`, async ({ page }) => {
    await openAsSuperAdmin(page, locale);
    await expectCardsLoaded(page, locale);
    const { roles } = catalogs[locale];

    for (const target of await page.locator("main [role='checkbox']").all()) {
      await expect(target).toHaveAccessibleName(/\S/);
      await expect(target).toHaveAccessibleDescription(/\S/);
    }
    // SuperAdmin's read-only checkboxes say why they can't be changed.
    for (const target of await card(page, locale, "SuperAdmin").getByRole("checkbox").all()) {
      await expect(target).toBeDisabled();
      await expect(target).toHaveAccessibleDescription(
        new RegExp(roles.card.superAdminExplanation.slice(0, 20)),
      );
    }
    for (const role of ["AcademicAdmin", "Marketing"] as const) {
      await expect(card(page, locale, role).getByRole("form")).toHaveAccessibleName(
        roles.form.label.replace("{role}", catalogs[locale].auth.roles[role]),
      );
      await expect(button(page, locale, role, "save")).toHaveAccessibleDescription(
        roles.form.noChanges,
      );
      await expect(card(page, locale, role).locator("fieldset > legend")).toHaveCount(
        GROUPS.length,
      );
    }
  });
}

test("saving, success, errors and changes made elsewhere are announced", async ({ page }) => {
  const world = newWorld();
  await injectFault(world, {
    method: "PUT",
    path: putPath("AcademicAdmin"),
    action: "delay",
    delayMs: 1_500,
  });
  await openAsSuperAdmin(page, "en", world);
  await expectCardsLoaded(page, "en");
  const { form: texts } = catalogs.en.roles;
  const academic = card(page, "en", "AcademicAdmin");

  // Saving: a polite status (the button label alone is not announced) and aria-busy.
  await box(page, "en", "AcademicAdmin", "users.read").check();
  await button(page, "en", "AcademicAdmin", "save").click();
  await expect(academic.getByRole("status").filter({ hasText: texts.saving })).toHaveCount(1);
  await expect(academic.getByRole("form")).toHaveAttribute("aria-busy", "true");

  // Success: a status, and focus moves to it.
  await expect(academic.getByRole("status").filter({ hasText: texts.savedTitle })).toBeVisible();
  await expect
    .poll(() => page.evaluate(() => document.activeElement?.textContent ?? ""))
    .toContain(texts.savedTitle);

  // An error: an alert, and focus moves to it.
  await injectFault(world, {
    method: "PUT",
    path: putPath("Marketing"),
    action: "respond",
    status: 404,
    code: "identity.role.not_found",
  });
  await box(page, "en", "Marketing", "marketing.manage").check();
  await button(page, "en", "Marketing", "save").click();
  await expect(
    card(page, "en", "Marketing").getByRole("alert").filter({ hasText: texts.errorTitle }),
  ).toBeVisible();
  await expect
    .poll(() => page.evaluate(() => document.activeElement?.textContent ?? ""))
    .toContain(texts.errorTitle);

  // Changed elsewhere: announced once, through the card's polite status (not a second live region).
  // OB-59: shown on AcademicAdmin, the role that can receive a different concurrent change.
  await box(page, "en", "AcademicAdmin", "academic.publish").check(); // unsaved edit
  await setRolePermissions(world, "AcademicAdmin", ["users.read", "academic.manage"]);
  await button(page, "en", "Marketing", "save").click(); // the fault is used up; its reload brings the change
  await expect(academic.getByText(texts.changedElsewhereTitle, { exact: true })).toBeVisible();
  await expect(
    academic.getByRole("status").filter({ hasText: texts.changedElsewhereTitle }),
  ).toHaveCount(1);
});

// ---- Reduced motion (WCAG 2.3.3 support; animations are short) ---------------------------------

test("with reduced motion the loading skeleton does not animate", async ({ page }) => {
  await page.emulateMedia({ reducedMotion: "reduce" });
  const world = newWorld();
  await injectFault(world, {
    method: "GET",
    path: "/api/v1/roles",
    action: "delay",
    delayMs: 2_500,
  });
  await openAsSuperAdmin(page, "en", world);
  const loading = page.getByRole("status").filter({ hasText: catalogs.en.roles.states.loading });
  await expect(loading).toBeVisible();
  const durations = await loading
    .locator(".animate-pulse")
    .evaluateAll((elements) =>
      elements.map((element) => parseFloat(getComputedStyle(element).animationDuration)),
    );
  expect(durations.length).toBeGreaterThan(0);
  expect(durations.every((seconds) => seconds <= 0.001)).toBe(true);
});

// ---- Layout at every requested width, both languages, with every message shown ------------------

for (const width of [360, 390, 768, 1024, 1280]) {
  for (const locale of LOCALES) {
    test(`layout at ${width} px (${locale}): no overflow, clipping or overlap`, async ({
      page,
    }) => {
      test.slow();
      await page.setViewportSize({ width, height: 900 });
      const world = newWorld();
      await openAsSuperAdmin(page, locale, world);
      await expectCardsLoaded(page, locale);
      const { form: texts } = catalogs[locale].roles;

      // The crowded state: unsaved edits with a summary, a changed-elsewhere warning, a success
      // message and a long error message.
      // OB-59: the crowded card is AcademicAdmin (it can hold several permissions).
      await box(page, locale, "AcademicAdmin", "users.read").check();
      await box(page, locale, "AcademicAdmin", "users.manage-status").check();
      await setRolePermissions(world, "AcademicAdmin", ["academic.manage"]);
      await box(page, locale, "Marketing", "marketing.manage").check();
      await button(page, locale, "Marketing", "save").click();
      await expect(
        card(page, locale, "AcademicAdmin").getByText(texts.changedElsewhereTitle, { exact: true }),
      ).toBeVisible();
      await injectFault(world, {
        method: "PUT",
        path: putPath("AcademicAdmin"),
        action: "respond",
        status: 422,
        body: {
          status: 422,
          code: "identity.role.permission_not_delegable",
          title: "x",
          detail: `${texts.uncertainDescription} ${texts.changedElsewhereDescription}`,
        },
      });
      await button(page, locale, "AcademicAdmin", "save").click();
      await expect(card(page, locale, "AcademicAdmin").getByRole("alert")).toBeVisible();

      const report = await page.evaluate(() => {
        const main = document.querySelector("main")!;
        const viewport = document.documentElement.clientWidth;
        const outside: string[] = [];
        const clipped: string[] = [];
        const overlapping: string[] = [];
        const name = (element: Element) =>
          `${element.tagName}.${element.getAttribute("data-slot") ?? ""}:${element.textContent?.trim().slice(0, 25) ?? ""}`;
        for (const element of main.querySelectorAll(
          "[role='checkbox'], button, label, legend, code, [data-slot='badge'], [data-slot='alert'], p",
        )) {
          const rect = element.getBoundingClientRect();
          if (rect.width === 0 || element.closest(".sr-only")) continue;
          if (rect.left < -0.5 || rect.right > viewport + 0.5) outside.push(name(element));
          const html = element as HTMLElement;
          // A checkbox's enlarged hit area (::after) overflows on purpose; its label is checked instead.
          if (element.getAttribute("role") === "checkbox") continue;
          if (html.clientWidth > 0 && html.scrollWidth > html.clientWidth + 1)
            clipped.push(name(element));
        }
        // Siblings in the rows that hold the label, code and badges, and Save, Reset and summary.
        for (const row of main.querySelectorAll("form .flex.flex-wrap, li .flex.flex-wrap")) {
          const children = [...row.children].filter(
            (child) => child.getBoundingClientRect().width > 0,
          );
          for (let i = 0; i < children.length; i++) {
            for (let j = i + 1; j < children.length; j++) {
              const [a, b] = [
                children[i]!.getBoundingClientRect(),
                children[j]!.getBoundingClientRect(),
              ];
              if (
                a.left < b.right - 0.5 &&
                b.left < a.right - 0.5 &&
                a.top < b.bottom - 0.5 &&
                b.top < a.bottom - 0.5
              ) {
                overlapping.push(`${name(children[i]!)} / ${name(children[j]!)}`);
              }
            }
          }
        }
        return {
          overflow: document.documentElement.scrollWidth - document.documentElement.clientWidth,
          outside,
          clipped,
          overlapping,
        };
      });
      expect(report).toEqual({ overflow: 0, outside: [], clipped: [], overlapping: [] });

      // Save and Reset stay reachable and usable.
      for (const role of ["AcademicAdmin", "Marketing"] as const) {
        await expect(button(page, locale, role, "reset")).toBeVisible();
      }
      await button(page, locale, "AcademicAdmin", "reset").click();
      await expect(box(page, locale, "AcademicAdmin", "academic.manage")).toBeChecked();
    });
  }
}
