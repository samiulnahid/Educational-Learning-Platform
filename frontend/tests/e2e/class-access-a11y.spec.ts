import { expect, test, type Page } from "@playwright/test";

import { type A11yTools, focusContrast, installColorTools, setTheme, tabTo } from "./support/a11y";
import { catalogs, LOCALES, type Locale } from "./support/i18n";
import { createUser, newWorld, setClassAccess, signInAs } from "./support/stub";

/**
 * Admin › Class access accessibility (S4.4, WCAG 2.2 AA target), against the TEST-ONLY stub API:
 * keyboard operation from search to save and the confirmation dialog, focus-indicator and text
 * contrast (light and dark, both languages), target size, and the layout from 360 to 1280 px.
 */

const PATH = "/admin/class-access";
const CLASS = (grade: number) =>
  `00000000-0000-7000-8000-00000000${String(1000 + grade).padStart(4, "0")}`;
const classLabel = (locale: Locale, grade: number) =>
  catalogs[locale].academic.classes[
    `grade${grade}` as keyof (typeof catalogs)["en"]["academic"]["classes"]
  ];

/** A SuperAdmin on the page with one Student (approved Classes 7 and 9; declared 6; primary 9) selected. */
async function openWithStudent(page: Page, locale: Locale, { suspended = false } = {}) {
  const world = newWorld();
  await signInAs(page.context(), "SuperAdmin", { language: locale, world });
  const student = await createUser({
    role: "Student",
    world,
    fullName: `A11y ${Date.now().toString(36)}`,
    preferredLanguage: locale,
    ...(suspended ? { status: "Suspended" as const, suspendedUntil: "2099-01-01T00:00:00Z" } : {}),
  });
  await setClassAccess(world, student.id, {
    approved: [CLASS(7), CLASS(9)],
    declared: CLASS(6),
    primary: CLASS(9),
  });
  await page.goto(PATH);
  const { picker, roles } = catalogs[locale].classAccess;
  await page.getByLabel(picker.roleLabel).selectOption({ label: roles.Student });
  await page.getByRole("button", { name: new RegExp(student.fullName) }).click();
  await expect(page.getByRole("heading", { level: 2, name: student.fullName })).toBeVisible();
  return { world, student };
}

test("the whole flow works with the keyboard; the dialog keeps focus and returns it on Escape", async ({
  page,
}) => {
  test.slow(); // many single Tab presses
  const world = newWorld();
  await signInAs(page.context(), "SuperAdmin", { language: "en", world });
  const staff = await createUser({
    role: "Marketing",
    world,
    fullName: `Keys ${Date.now().toString(36)}`,
    preferredLanguage: "en",
  });
  await setClassAccess(world, staff.id, { classIds: [CLASS(6)] });
  await page.goto(PATH);
  const { picker, editor } = catalogs.en.classAccess;

  // Role and search with the keyboard (native select, Enter submits the search).
  const role = page.getByLabel(picker.roleLabel);
  await tabTo(page, role);
  await page.keyboard.press("ArrowDown"); // Marketing
  await expect(role).toHaveValue("Marketing");
  await tabTo(page, page.getByRole("searchbox", { name: picker.searchLabel }));
  await page.keyboard.type(staff.fullName);
  await page.keyboard.press("Enter");
  const account = page.getByRole("button", { name: new RegExp(staff.fullName) });
  await tabTo(page, account);
  await page.keyboard.press("Enter");
  await expect(account).toHaveAttribute("aria-pressed", "true");

  // Toggle with Space; Save asks (a removal); Escape closes the dialog and returns focus to Save.
  const six = page.getByRole("checkbox", { name: classLabel("en", 6), exact: true });
  await tabTo(page, six);
  await page.keyboard.press("Space");
  await expect(six).not.toBeChecked();
  const save = page.getByRole("button", { name: editor.save, exact: true });
  await tabTo(page, save);
  await page.keyboard.press("Enter");
  const dialog = page.getByRole("alertdialog");
  await expect(dialog).toBeVisible();
  for (let index = 0; index < 4; index++) {
    await page.keyboard.press("Tab");
    expect(await dialog.evaluate((element) => element.contains(document.activeElement))).toBe(true);
  }
  await page.keyboard.press("Escape");
  await expect(dialog).toHaveCount(0);
  await expect(save).toBeFocused();

  // Confirm with the keyboard: the success message takes focus.
  await page.keyboard.press("Enter");
  await expect(dialog).toBeVisible();
  await tabTo(page, dialog.getByRole("button", { name: editor.confirmStaff }));
  await page.keyboard.press("Enter");
  const saved = page.getByRole("status").filter({ hasText: editor.savedTitle });
  await expect(saved).toBeVisible();
  await expect(page.locator(":focus")).toContainText(editor.savedTitle);
});

for (const theme of ["light", "dark"] as const) {
  test(`focus indicators reach 3:1 (${theme})`, async ({ page }) => {
    await page.emulateMedia({ reducedMotion: "reduce" });
    await installColorTools(page);
    await openWithStudent(page, "en");
    await setTheme(page, theme);
    const { picker, editor } = catalogs.en.classAccess;
    await page.getByRole("checkbox", { name: classLabel("en", 8), exact: true }).check();

    for (const target of [
      page.getByLabel(picker.roleLabel),
      page.getByRole("searchbox", { name: picker.searchLabel }),
      page.getByRole("button", { name: picker.search, exact: true }),
      page.getByRole("checkbox", { name: classLabel("en", 5), exact: true }),
      page.getByRole("button", { name: editor.save, exact: true }),
      page.getByRole("button", { name: editor.reset }),
      page.getByRole("button", { name: editor.clearAll }),
    ]) {
      await tabTo(page, target);
      expect(await focusContrast(target)).toBeGreaterThanOrEqual(3);
    }
  });

  for (const locale of LOCALES) {
    test(`every text reaches the AA contrast minimum (${theme}, ${locale})`, async ({ page }) => {
      await page.emulateMedia({ reducedMotion: "reduce" });
      await installColorTools(page);
      // Suspended: the status badge, the account notes and the "no access" warning are measured too.
      await openWithStudent(page, locale, { suspended: true });
      await page.getByRole("checkbox", { name: classLabel(locale, 9), exact: true }).uncheck();
      await page.mouse.move(0, 0);
      await setTheme(page, theme);

      const measure = (selector: string) =>
        page
          .locator(selector)
          .evaluate((root) =>
            (window as unknown as { __a11y: A11yTools }).__a11y.textContrasts(root),
          );
      const main = await measure("main");
      expect(main.length).toBeGreaterThan(30);
      expect(main.filter((result) => result.ratio < result.needed)).toEqual([]);

      await page
        .getByRole("button", { name: catalogs[locale].classAccess.editor.save, exact: true })
        .click();
      await expect(page.getByRole("alertdialog")).toBeVisible();
      const dialog = await measure("[role='alertdialog']");
      expect(dialog.length).toBeGreaterThan(3);
      expect(dialog.filter((result) => result.ratio < result.needed)).toEqual([]);
    });
  }
}

test("checkboxes (with their labels) and controls have targets of at least 24 × 24 px", async ({
  page,
}) => {
  await openWithStudent(page, "en");
  const smallBoxes = await page
    .locator("main [role='checkbox']:not([disabled])")
    .evaluateAll((boxes) =>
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
              hit?.closest("li")?.contains(element) === true ||
              (hit?.closest("label") as HTMLLabelElement | null)?.htmlFor === element.id
            );
          });
        })
        .map((element) => element.id),
    );
  expect(smallBoxes).toEqual([]);

  const small = await page
    // Radix keeps a hidden native input next to each checkbox (aria-hidden): not a target.
    .locator(
      "main button:visible:not([role='checkbox']), main select:visible, main input:visible:not([aria-hidden='true'])",
    )
    .evaluateAll((elements) =>
      elements
        .map((element) => {
          const { width, height } = element.getBoundingClientRect();
          return { name: element.textContent?.trim() || element.id, width, height };
        })
        .filter(({ width, height }) => width < 24 || height < 24),
    );
  expect(small).toEqual([]);
});

for (const width of [360, 768, 1280]) {
  for (const locale of LOCALES) {
    test(`layout at ${width} px (${locale}): no horizontal overflow`, async ({ page }) => {
      await page.setViewportSize({ width, height: 900 });
      await openWithStudent(page, locale);
      await page.getByRole("checkbox", { name: classLabel(locale, 9), exact: true }).uncheck();

      const overflow = await page.evaluate(() => {
        const viewport = document.documentElement.clientWidth;
        const main = document.querySelector("main")!;
        const outside = [...main.querySelectorAll<HTMLElement>("*")]
          .filter((element) => {
            const { right, width: elementWidth } = element.getBoundingClientRect();
            return elementWidth > 0 && right > viewport + 1;
          })
          .map((element) => element.tagName + "." + element.className.toString().slice(0, 40));
        return {
          page: document.documentElement.scrollWidth > viewport + 1,
          outside: outside.slice(0, 5),
        };
      });
      expect(overflow).toEqual({ page: false, outside: [] });
    });
  }
}
