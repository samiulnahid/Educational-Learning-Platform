import { expect, test, type Page } from "@playwright/test";

import { catalogs, format, isMobile, trackBrowserErrors, type Locale } from "./support/i18n";
import { injectFault, newWorld, setRolePermissions, signInAs } from "./support/stub";

/**
 * L1.3: Admin › Academic structure against the TEST-ONLY stub API (stub-academic.mjs mirrors the real
 * contract). Navigation and server-side permission checks, the edition and classes, creating subjects
 * and the lower levels, translations, the lifecycle with confirmations, visibility through ancestors,
 * Rules A and B, keyboard reordering, conflicts, both languages, and basic accessibility (one h1,
 * labelled controls, no horizontal scrolling at 360 px, no console or CSP errors).
 */

const en = catalogs.en;
const a = en.academic;
const CLASS_9 = "00000000-0000-7000-8000-000000001009";
const CLASS_6 = "00000000-0000-7000-8000-000000001006";

async function asSuperAdmin(page: Page, locale: Locale = "en", world = newWorld()) {
  await signInAs(page.context(), "SuperAdmin", { language: locale, world });
  return world;
}

/** Creates a subject through the UI on the class page and opens it. */
async function createSubject(
  page: Page,
  classId: string,
  code: string,
  bnName: string,
  enName = "",
) {
  await page.goto(`/admin/academic/classes/${classId}`);
  await page.getByRole("button", { name: format(a.create.add, { kind: a.kinds.Subject }) }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByLabel(a.create.code).fill(code);
  await dialog.getByLabel(a.create.bnName).fill(bnName);
  if (enName) await dialog.getByLabel(a.create.enName).fill(enName);
  await dialog.getByRole("button", { name: a.create.submit }).click();
  await expect(dialog).toBeHidden();
  await page.getByRole("link", { name: enName || bnName, exact: true }).click();
  await expect(page).toHaveURL(/\/admin\/academic\/subjects\//, { timeout: 15_000 });
  await expect(page.getByRole("heading", { level: 1, name: enName || bnName })).toBeVisible({
    timeout: 15_000,
  });
}

/** Creates a child on the current item's page and opens it. */
async function createChild(page: Page, kind: "Chapter" | "Topic" | "Subtopic", bnName: string) {
  await page.getByRole("button", { name: format(a.create.add, { kind: a.kinds[kind] }) }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByLabel(a.create.bnName).fill(bnName);
  await dialog.getByRole("button", { name: a.create.submit }).click();
  await expect(dialog).toBeHidden();
  await page.getByRole("link", { name: bnName, exact: true }).click();
  await expect(page.getByRole("heading", { level: 1, name: bnName })).toBeVisible({
    timeout: 15_000,
  });
}

/** Creates a child on the current item's page and stays there. */
async function addOnPage(page: Page, kind: "Chapter" | "Topic" | "Subtopic", bnName: string) {
  await page.getByRole("button", { name: format(a.create.add, { kind: a.kinds[kind] }) }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByLabel(a.create.bnName).fill(bnName);
  await dialog.getByRole("button", { name: a.create.submit }).click();
  await expect(dialog).toBeHidden();
  await expect(page.getByRole("link", { name: bnName, exact: true })).toBeVisible();
}

const statusGroup = (page: Page) => page.getByRole("group", { name: a.node.stateLabel });

async function confirm(page: Page, button: string) {
  await page.getByRole("button", { name: button, exact: true }).first().click();
  await page.getByRole("alertdialog").getByRole("button", { name: button, exact: true }).click();
}

test.describe("access", () => {
  test("SuperAdmin sees the navigation entry; without academic.manage the page is the 404 page", async ({
    page,
  }) => {
    const world = await asSuperAdmin(page);
    await page.goto("/admin");
    // On phones the navigation is in a drawer; the link is checked where it is shown directly.
    if (!isMobile(page)) {
      await expect(page.getByRole("link", { name: en.navigation.panels.academic })).toBeVisible();
    }

    const other = await page.context().browser()!.newContext();
    const otherPage = await other.newPage();
    await signInAs(other, "AcademicAdmin", { language: "en", world });
    await otherPage.goto("/admin/academic");
    await expect(otherPage.getByRole("heading", { level: 1, name: a.page.title })).toHaveCount(0);
    await expect(otherPage.getByRole("heading", { name: en.common.notFound.title })).toBeVisible();
    await expect(otherPage.getByRole("link", { name: en.navigation.panels.academic })).toHaveCount(
      0,
    );

    await setRolePermissions(world, "AcademicAdmin", ["academic.manage"]);
    await otherPage.goto("/admin/academic");
    await expect(otherPage.getByRole("heading", { level: 1, name: a.page.title })).toBeVisible();
    await other.close();
  });

  test("an AcademicAdmin with academic.manage only edits, but is not offered publishing", async ({
    page,
  }) => {
    const world = newWorld();
    await setRolePermissions(world, "AcademicAdmin", ["academic.manage"]);
    await signInAs(page.context(), "AcademicAdmin", { language: "en", world });
    await createSubject(page, CLASS_6, "ART", "চারুকলা");

    await expect(page.getByRole("button", { name: a.lifecycle.publish, exact: true })).toHaveCount(
      0,
    );
    await expect(page.getByText(a.lifecycle.publishPermissionNeeded)).toBeVisible();
    await expect(
      page.getByRole("button", { name: a.lifecycle.archive, exact: true }),
    ).toBeVisible();
  });
});

test.describe("overview and classes", () => {
  for (const locale of ["en", "bn"] as const) {
    test(`the provisional edition and Classes 5–12 (${locale})`, async ({ page }) => {
      const errors = trackBrowserErrors(page);
      await asSuperAdmin(page, locale);
      await page.goto("/admin/academic");
      const t = catalogs[locale].academic;

      await expect(page.getByRole("heading", { level: 1 })).toHaveText(t.page.title);
      await expect(page.getByRole("heading", { level: 1 })).toHaveCount(1);
      const edition = page.getByTestId("academic-edition");
      await expect(edition).toContainText(t.editions["NCTB-BN-INITIAL"]);
      await expect(edition).toContainText(t.overview.provisional);
      const classes = page.getByTestId("academic-class");
      await expect(classes).toHaveCount(8);
      for (let grade = 5; grade <= 12; grade++) {
        await expect(
          page.getByRole("link", {
            name: t.classes[`grade${grade}` as keyof typeof t.classes],
            exact: true,
          }),
        ).toBeVisible();
      }
      expect(errors).toEqual([]);
    });
  }

  test("no horizontal scrolling at 360 px", async ({ page }) => {
    await page.setViewportSize({ width: 360, height: 800 });
    await asSuperAdmin(page);
    for (const path of ["/admin/academic", `/admin/academic/classes/${CLASS_9}`]) {
      await page.goto(path);
      await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
      expect(
        await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth),
      ).toBe(true);
    }
  });
});

test.describe("subjects", () => {
  test("create with groups (Class 9), validation, a taken code, settings", async ({ page }) => {
    await asSuperAdmin(page);
    await page.goto(`/admin/academic/classes/${CLASS_9}`);
    await page
      .getByRole("button", { name: format(a.create.add, { kind: a.kinds.Subject }) })
      .click();
    const dialog = page.getByRole("dialog");

    // Browser-side validation mirrors the API.
    await dialog.getByLabel(a.create.code).fill("bad code");
    await dialog.getByRole("button", { name: a.create.submit }).click();
    await expect(dialog.getByText(a.validation.codeInvalid)).toBeVisible();
    await expect(dialog.getByText(a.validation.nameRequired)).toBeVisible();

    await dialog.getByLabel(a.create.code).fill("phy");
    await dialog.getByLabel(en.academic.groups.Science).check();
    await dialog.getByLabel(a.create.bnName).fill("পদার্থবিজ্ঞান");
    await dialog.getByLabel(a.create.enName).fill("Physics");
    await dialog.getByRole("button", { name: a.create.submit }).click();
    await expect(dialog).toBeHidden();
    await expect(
      page
        .getByRole("status")
        .filter({ hasText: format(a.create.created, { name: "পদার্থবিজ্ঞান" }) }),
    ).toBeVisible();
    const row = page.getByTestId("academic-node-row").filter({ hasText: "Physics" });
    await expect(row).toContainText("PHY");
    await expect(row).toContainText(format(a.list.groups, { groups: a.groups.Science }));
    await expect(row).toContainText(a.status.Draft);

    // The same code again: the API's refusal is explained in the dialog.
    await page
      .getByRole("button", { name: format(a.create.add, { kind: a.kinds.Subject }) })
      .click();
    await dialog.getByLabel(a.create.code).fill("PHY");
    await dialog.getByLabel(a.create.bnName).fill("রসায়ন");
    await dialog.getByRole("button", { name: a.create.submit }).click();
    await expect(dialog.getByRole("alert")).toHaveText(a.errors.academic_subject_code_taken);
    await dialog.getByRole("button", { name: a.actions.close }).click();

    // Settings: code and groups.
    await row.getByRole("link", { name: "Physics" }).click();
    const settings = page.getByRole("form", { name: a.settings.title });
    await settings.getByLabel(a.create.code).fill("PHY-1");
    await settings.getByLabel(a.groups.Humanities).check();
    await settings.getByRole("button", { name: a.settings.save }).click();
    await expect(settings.getByRole("status")).toHaveText(a.settings.saved);
    await expect(page.getByText("PHY-1").first()).toBeVisible();
  });

  test("Classes 5–8 offer no groups", async ({ page }) => {
    await asSuperAdmin(page);
    await page.goto(`/admin/academic/classes/${CLASS_6}`);
    await page
      .getByRole("button", { name: format(a.create.add, { kind: a.kinds.Subject }) })
      .click();
    await expect(page.getByRole("dialog").getByLabel(a.groups.Science)).toHaveCount(0);
  });

  test("lifecycle: publish, unpublish, archive (read-only), restore; delete a never-published draft", async ({
    page,
  }) => {
    await asSuperAdmin(page);
    await createSubject(page, CLASS_6, "GEO", "ভূগোল", "Geography");

    await page.getByRole("button", { name: a.lifecycle.publish, exact: true }).click();
    await expect(statusGroup(page)).toContainText(a.status.Published);
    await expect(statusGroup(page)).toContainText(a.visibility.Visible);
    await confirm(page, a.lifecycle.unpublish);
    await expect(statusGroup(page)).toContainText(a.status.Draft);
    await confirm(page, a.lifecycle.archive);
    await expect(statusGroup(page)).toContainText(a.status.Archived);
    await expect(page.getByText(a.translations.archivedReadOnly).first()).toBeVisible();
    await expect(
      page.getByRole("button", { name: format(a.create.add, { kind: a.kinds.Chapter }) }),
    ).toHaveCount(0);
    await page.getByRole("button", { name: a.lifecycle.restore, exact: true }).click();
    await expect(statusGroup(page)).toContainText(a.status.Draft);
    // Published once: no delete is offered.
    await expect(page.getByRole("button", { name: a.lifecycle.delete, exact: true })).toHaveCount(
      0,
    );

    // A never-published draft can be deleted (soft delete); the page goes back to the class.
    await createSubject(page, CLASS_6, "TMP", "অস্থায়ী");
    await confirm(page, a.lifecycle.delete);
    await expect(page).toHaveURL(new RegExp(`/admin/academic/classes/${CLASS_6}$`));
    await expect(page.getByRole("link", { name: "অস্থায়ী", exact: true })).toHaveCount(0);
  });

  test("translations: add English, required Bangla while published, conflicts", async ({
    page,
  }) => {
    const world = await asSuperAdmin(page);
    await createSubject(page, CLASS_6, "BAN", "বাংলা সাহিত্য");

    const english = page.getByRole("form", {
      name: format(a.translations.formLabel, { language: a.languages.en }),
    });
    await english.getByLabel(a.translations.name).fill("Bangla");
    await english
      .getByRole("button", { name: format(a.translations.add, { language: a.languages.en }) })
      .click();
    await expect(english.getByRole("status")).toHaveText(
      format(a.translations.saved, { language: a.languages.en }),
    );
    await expect(statusGroup(page)).toContainText(a.node.complete);

    await page.getByRole("button", { name: a.lifecycle.publish, exact: true }).click();
    await expect(statusGroup(page)).toContainText(a.status.Published);
    const bangla = page.getByRole("form", {
      name: format(a.translations.formLabel, { language: a.languages.bn }),
    });
    await bangla
      .getByRole("button", { name: format(a.translations.remove, { language: a.languages.bn }) })
      .click();
    await page
      .getByRole("alertdialog")
      .getByRole("button", { name: a.translations.removeConfirm })
      .click();
    await expect(bangla.getByRole("alert")).toHaveText(
      a.errors.academic_translation_required_language,
    );

    // A change made elsewhere meanwhile: the API refuses the stale version and the page explains it.
    const subjectId = page.url().split("/").at(-1)!;
    await injectFault(world, {
      method: "PUT",
      path: `/api/v1/academic/subjects/${subjectId}/translations/en`,
      action: "respond",
      status: 409,
      body: { status: 409, title: "x", code: "academic.node.version_conflict" },
    });
    await english.getByLabel(a.translations.name).fill("Bangla language");
    await english
      .getByRole("button", { name: format(a.translations.save, { language: a.languages.en }) })
      .click();
    await expect(english.getByRole("alert")).toHaveText(a.errors.academic_node_version_conflict);
  });
});

// Review M1: the API replaces a subject's whole group set on every save, so the settings form must
// never save while it does not know whether the subject's class has groups (it would send none).
test.describe("subject settings and the class (review M1)", () => {
  /** Creates a Class 9 subject with the Science group and opens it; returns its id. */
  async function createGroupedSubject(page: Page, code: string, bnName: string) {
    await page.goto(`/admin/academic/classes/${CLASS_9}`);
    await page
      .getByRole("button", { name: format(a.create.add, { kind: a.kinds.Subject }) })
      .click();
    const dialog = page.getByRole("dialog");
    await dialog.getByLabel(a.create.code).fill(code);
    await dialog.getByLabel(a.groups.Science).check();
    await dialog.getByLabel(a.create.bnName).fill(bnName);
    await dialog.getByRole("button", { name: a.create.submit }).click();
    await expect(dialog).toBeHidden();
    await page.getByRole("link", { name: bnName, exact: true }).click();
    await expect(page).toHaveURL(/\/admin\/academic\/subjects\//, { timeout: 15_000 });
    await expect(page.getByRole("heading", { level: 1, name: bnName })).toBeVisible({
      timeout: 15_000,
    });
    return page.url().split("/").at(-1)!;
  }

  const settingsForm = (page: Page) => page.getByRole("form", { name: a.settings.title });

  /** Every settings save (PUT of the subject) the browser sends from now on. */
  function recordSettingsSaves(page: Page, subjectId: string) {
    const bodies: { code: string; groups: string[] }[] = [];
    page.on("request", (request) => {
      if (
        request.method() === "PUT" &&
        new URL(request.url()).pathname === `/api/v1/academic/subjects/${subjectId}`
      ) {
        bodies.push(request.postDataJSON());
      }
    });
    return bodies;
  }

  async function save(page: Page) {
    await settingsForm(page).getByRole("button", { name: a.settings.save }).click();
    await expect(settingsForm(page).getByRole("status")).toHaveText(a.settings.saved);
  }

  test("while the class is loading, nothing can be saved", async ({ page }) => {
    const world = await asSuperAdmin(page);
    const subjectId = await createGroupedSubject(page, "BIO", "জীববিজ্ঞান");
    const saves = recordSettingsSaves(page, subjectId);

    await injectFault(world, {
      method: "GET",
      path: "/api/v1/academic/classes",
      action: "delay",
      delayMs: 4_000,
    });
    await page.reload();
    const settings = settingsForm(page);
    await expect(settings.getByRole("status")).toHaveText(a.settings.classLoading);
    await expect(settings.getByRole("button", { name: a.settings.save })).toBeDisabled();
    await expect(settings.getByLabel(a.create.code)).toBeDisabled();
    await expect(settings.getByText(a.settings.noGroups)).toHaveCount(0);

    // Once the class is known, the subject's groups are shown and saving is possible again.
    await expect(settings.getByLabel(a.groups.Science)).toBeChecked({ timeout: 15_000 });
    await expect(settings.getByRole("button", { name: a.settings.save })).toBeEnabled();
    expect(saves).toEqual([]);
  });

  test("when the class cannot be loaded, nothing can be saved and the class can be loaded again", async ({
    page,
  }) => {
    const world = await asSuperAdmin(page);
    const subjectId = await createGroupedSubject(page, "CHE", "রসায়ন");
    const saves = recordSettingsSaves(page, subjectId);

    // Every attempt fails (the first request and the query's automatic retries of a 5xx).
    await injectFault(world, {
      method: "GET",
      path: "/api/v1/academic/classes",
      action: "respond",
      status: 500,
      times: 3,
    });
    await page.reload();
    const settings = settingsForm(page);
    await expect(settings.getByRole("alert")).toContainText(a.settings.classLoadError, {
      timeout: 15_000,
    });
    await expect(settings.getByRole("button", { name: a.settings.save })).toBeDisabled();
    await expect(settings.getByLabel(a.create.code)).toBeDisabled();
    await expect(settings.getByText(a.settings.noGroups)).toHaveCount(0);
    // Pressing Enter in the field cannot submit either.
    await settings.getByLabel(a.create.code).press("Enter");
    expect(saves).toEqual([]);

    await settings.getByRole("button", { name: a.settings.classRetry }).click();
    await expect(settings.getByLabel(a.groups.Science)).toBeChecked();
    await expect(settings.getByRole("button", { name: a.settings.save })).toBeEnabled();
    await expect(settings.getByRole("alert")).toHaveCount(0);
    expect(saves).toEqual([]);
  });

  test("Class 9: a code change keeps the groups; a group change sends the complete set", async ({
    page,
  }) => {
    await asSuperAdmin(page);
    const subjectId = await createGroupedSubject(page, "MAT", "উচ্চতর গণিত");
    const saves = recordSettingsSaves(page, subjectId);
    const settings = settingsForm(page);

    await settings.getByLabel(a.create.code).fill("MAT-2");
    await save(page);
    expect(saves.at(-1)).toMatchObject({ code: "MAT-2", groups: ["Science"] });
    await expect(settings.getByLabel(a.groups.Science)).toBeChecked();

    await settings.getByLabel(a.groups.BusinessStudies).check();
    await save(page);
    expect(saves.at(-1)?.groups).toEqual(["Science", "BusinessStudies"]);

    await settings.getByLabel(a.groups.Science).uncheck();
    await save(page);
    expect(saves.at(-1)?.groups).toEqual(["BusinessStudies"]);
    expect(saves).toHaveLength(3);
  });

  test("Classes 5–8: no groups are offered and a save sends none (unchanged)", async ({ page }) => {
    await asSuperAdmin(page);
    await createSubject(page, CLASS_6, "GEO", "ভূগোল");
    const subjectId = page.url().split("/").at(-1)!;
    const saves = recordSettingsSaves(page, subjectId);
    const settings = settingsForm(page);

    await expect(settings.getByText(a.settings.noGroups)).toBeVisible();
    await expect(settings.getByLabel(a.groups.Science)).toHaveCount(0);
    await settings.getByLabel(a.create.code).fill("GEO-6");
    await save(page);
    expect(saves).toEqual([expect.objectContaining({ code: "GEO-6", groups: [] })]);
  });
});

test.describe("hierarchy", () => {
  test("chapter, topic, subtopic with the location trail and HiddenByAncestor", async ({
    page,
  }) => {
    await asSuperAdmin(page);
    await createSubject(page, CLASS_9, "MATH", "গণিত", "Mathematics");
    await createChild(page, "Chapter", "সংখ্যা");
    await createChild(page, "Topic", "ভগ্নাংশ");
    await createChild(page, "Subtopic", "দশমিক");

    const trail = page.getByRole("navigation", { name: a.trail.label });
    for (const step of [
      a.page.title,
      a.classes.grade9,
      "Mathematics",
      "সংখ্যা",
      "ভগ্নাংশ",
      "দশমিক",
    ]) {
      await expect(trail).toContainText(step);
    }
    // A subtopic has no children.
    for (const kind of ["Chapter", "Topic", "Subtopic"] as const) {
      await expect(
        page.getByRole("button", { name: format(a.create.add, { kind: a.kinds[kind] }) }),
      ).toHaveCount(0);
    }

    // Published below a draft: hidden by an ancestor.
    await page.getByRole("button", { name: a.lifecycle.publish, exact: true }).click();
    await expect(statusGroup(page)).toContainText(a.visibility.HiddenByAncestor);
  });

  test("Rule A: nothing is created below an archived higher ancestor; Rule B: no reorder under an archived parent", async ({
    page,
  }) => {
    await asSuperAdmin(page);
    await createSubject(page, CLASS_6, "SCI", "বিজ্ঞান");
    const subjectUrl = page.url();
    await addOnPage(page, "Chapter", "শব্দ");
    await createChild(page, "Chapter", "আলো");
    const chapterUrl = page.url();
    await addOnPage(page, "Topic", "প্রতিফলন");
    await addOnPage(page, "Topic", "প্রতিসরণ");

    await page.goto(subjectUrl);
    await expect(page.getByRole("button", { name: a.reorder.start })).toBeVisible();
    await confirm(page, a.lifecycle.archive);
    await expect(page.getByText(a.list.parentArchived)).toBeVisible();
    // Rule B: the two chapters of the archived subject keep their order.
    await expect(page.getByRole("button", { name: a.reorder.start })).toHaveCount(0);

    // Rule B counts the DIRECT parent only: the chapter is a draft, so its topics can still be reordered.
    await page.goto(chapterUrl);
    await expect(page.getByRole("button", { name: a.reorder.start })).toBeVisible();

    // The chapter is still a draft, but its subject is archived: the API refuses a new topic (Rule A).
    await page.getByRole("button", { name: format(a.create.add, { kind: a.kinds.Topic }) }).click();
    const dialog = page.getByRole("dialog");
    await dialog.getByLabel(a.create.bnName).fill("বিচ্ছুরণ");
    await dialog.getByRole("button", { name: a.create.submit }).click();
    await expect(dialog.getByRole("alert")).toHaveText(a.errors.academic_node_parent_archived);
  });

  test("keyboard reordering saves the whole order", async ({ page }) => {
    await asSuperAdmin(page);
    await createSubject(page, CLASS_6, "ENG", "ইংরেজি");
    for (const name of ["প্রথম", "দ্বিতীয়", "তৃতীয়"]) await addOnPage(page, "Chapter", name);

    await page.getByRole("button", { name: a.reorder.start }).click();
    const moveUp = page.getByRole("button", { name: format(a.reorder.moveUp, { name: "তৃতীয়" }) });
    await moveUp.focus();
    await page.keyboard.press("Enter");
    await page
      .getByRole("button", { name: format(a.reorder.moveUp, { name: "তৃতীয়" }) })
      .press("Enter");
    await expect(page.getByTestId("academic-reorder-item").first()).toContainText("তৃতীয়");
    await page.getByRole("button", { name: a.reorder.save }).click();
    await expect(page.getByRole("status").filter({ hasText: a.reorder.saved })).toBeVisible();
    const chapters = page
      .getByRole("list", { name: a.kindsPlural.Chapter })
      .getByTestId("academic-node-row");
    await expect(chapters).toHaveCount(3);
    await expect(chapters.first()).toContainText("তৃতীয়");
    await expect(chapters.last()).toContainText("দ্বিতীয়");
  });
});

test.describe("language", () => {
  test("Bangla interface, English fallback marker and Bangla error messages", async ({ page }) => {
    const errors = trackBrowserErrors(page);
    await asSuperAdmin(page, "bn");
    const b = catalogs.bn.academic;
    await page.goto(`/admin/academic/classes/${CLASS_6}`);
    await expect(page.getByRole("heading", { level: 1 })).toHaveText(b.classes.grade6);
    await page
      .getByRole("button", { name: format(b.create.add, { kind: b.kinds.Subject }) })
      .click();
    const dialog = page.getByRole("dialog");
    await dialog.getByLabel(b.create.code).fill("HIS");
    await dialog.getByLabel(b.create.bnName).fill("ইতিহাস");
    await dialog.getByRole("button", { name: b.create.submit }).click();
    await expect(dialog).toBeHidden();
    const row = page.getByTestId("academic-node-row").filter({ hasText: "ইতিহাস" });
    await expect(row).toContainText(b.status.Draft);
    await expect(row).toContainText(format(b.node.missing, { languages: b.languages.en }));
    if (!isMobile(page)) expect(errors).toEqual([]);
  });
});
