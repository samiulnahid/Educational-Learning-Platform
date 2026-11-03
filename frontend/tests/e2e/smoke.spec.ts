import { expect, test, type Page } from "@playwright/test";

/** Fails the test if the page logs a console error or throws an uncaught exception. */
function trackBrowserErrors(page: Page): string[] {
  const errors: string[] = [];
  page.on("console", (message) => {
    if (message.type() === "error") errors.push(message.text());
  });
  page.on("pageerror", (error) => errors.push(error.message));
  return errors;
}

const isMobile = (page: Page) => (page.viewportSize()?.width ?? 1280) < 768;

test.describe("public website", () => {
  test("homepage renders hero, sections and footer", async ({ page }) => {
    const errors = trackBrowserErrors(page);
    await page.goto("/");

    await expect(page.getByRole("heading", { level: 1 })).toHaveText(
      "Learn with clarity, one topic at a time",
    );
    for (const heading of [
      "A complete learning companion for school",
      "Built around how students learn best",
      "Everything needed to learn, practise and revise",
      "Ready to start learning?",
    ]) {
      await expect(page.getByRole("heading", { level: 2, name: heading })).toBeVisible();
    }
    await expect(page.getByRole("contentinfo")).toBeVisible();
    expect(errors).toEqual([]);
  });

  test("header navigation works on every screen size", async ({ page }) => {
    await page.goto("/");

    if (isMobile(page)) {
      await page.getByRole("button", { name: "Open menu" }).click();
      const drawer = page.getByRole("dialog");
      await expect(drawer).toBeVisible();
      await drawer.getByRole("link", { name: "Features" }).click();
      await expect(drawer).toBeHidden();
    } else {
      await page
        .getByRole("navigation", { name: "Main" })
        .getByRole("link", { name: "Features" })
        .click();
    }
    await expect(page).toHaveURL(/#features$/);
  });
});

test.describe("auth pages", () => {
  for (const [path, heading] of [
    ["/login", "Log in"],
    ["/register", "Create your account"],
    ["/forgot-password", "Forgot your password?"],
    ["/reset-password", "Set a new password"],
  ] as const) {
    test(`${path} renders a disabled form with a notice`, async ({ page }) => {
      const errors = trackBrowserErrors(page);
      await page.goto(path);

      await expect(page.getByRole("heading", { level: 1 })).toHaveText(heading);
      await expect(page.getByText("Accounts are not available yet")).toBeVisible();
      await expect(
        page.getByRole("button", {
          name: /log in|create account|send reset link|update password/i,
        }),
      ).toBeDisabled();
      expect(errors).toEqual([]);
    });
  }
});

test.describe("panels", () => {
  for (const [path, panel] of [
    ["/student", "Student"],
    ["/admin", "Admin"],
    ["/marketing", "Marketing"],
  ] as const) {
    test(`${panel} panel layout renders`, async ({ page }) => {
      const errors = trackBrowserErrors(page);
      await page.goto(path);

      await expect(page.getByRole("heading", { level: 1 })).toHaveText("Dashboard");
      await expect(page.getByRole("navigation", { name: "breadcrumb" })).toContainText(panel);

      if (isMobile(page)) {
        await page.getByRole("button", { name: "Open navigation" }).click();
      }
      const nav = page.getByRole("navigation", { name: `${panel} navigation` });
      await expect(nav.getByRole("link", { name: "Dashboard" })).toHaveAttribute(
        "aria-current",
        "page",
      );
      expect(errors).toEqual([]);
    });
  }
});

test("unknown routes show the custom 404 page", async ({ page }) => {
  const response = await page.goto("/this-page-does-not-exist");

  expect(response?.status()).toBe(404);
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Page not found");
  await expect(page.getByRole("link", { name: "Go to homepage" })).toBeVisible();
});

test("internal links on every page resolve", async ({ page, request }, testInfo) => {
  test.skip(testInfo.project.name !== "desktop", "Link targets do not depend on the viewport.");
  const pages = [
    "/",
    "/login",
    "/register",
    "/forgot-password",
    "/reset-password",
    "/student",
    "/admin",
    "/marketing",
  ];
  const targets = new Set<string>();

  for (const path of pages) {
    await page.goto(path);
    const hrefs = await page
      .locator("a[href^='/']")
      .evaluateAll((links) => links.map((link) => link.getAttribute("href") ?? ""));
    hrefs.forEach((href) => targets.add(href.split("#")[0] || "/"));
  }

  for (const target of targets) {
    const response = await request.get(target);
    expect(response.status(), `link target ${target}`).toBeLessThan(400);
  }
});
