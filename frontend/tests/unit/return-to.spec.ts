import { expect, test } from "@playwright/test";

import {
  areaOf,
  landingPathFor,
  loginUrl,
  signedInUrl,
  validateReturnTo,
} from "@/lib/auth/return-to";
import { canAccessPanel, homePathFor, isRole, panelOf, ROLES } from "@/lib/auth/roles";

test.describe("validateReturnTo (open-redirect protection)", () => {
  for (const [input, expected] of [
    ["/student", "/student"],
    ["/admin/users?page=2", "/admin/users?page=2"],
    ["/marketing?tab=1#section", "/marketing?tab=1"], // the hash is dropped
    ["/student/./x/../y", "/student/y"], // normalized
    ["/student?lp_resumed=1&tab=2", "/student?tab=2"], // the one-time marker is removed
  ] as const) {
    test(`accepts ${input}`, () => {
      expect(validateReturnTo(input)).toBe(expected);
    });
  }

  for (const [name, input] of [
    ["empty", ""],
    ["null", null],
    ["undefined", undefined],
    ["protocol-relative", "//evil.example/student"],
    ["backslash protocol-relative", "/\\evil.example/student"],
    ["backslash anywhere", "/student\\..\\x"],
    ["absolute URL", "https://evil.example/student"],
    ["javascript: URL", "javascript:alert(1)"],
    ["data: URL", "data:text/html,x"],
    ["relative path", "student"],
    ["public page", "/en/login"],
    ["prefixed panel", "/bn/student"],
    ["dev page", "/dev/health"],
    ["home", "/"],
    ["look-alike area", "/students"],
    ["userinfo trick", "/student@evil.example"],
    ["traversal out of the panels", "/student/../../en/login"],
    ["encoded slashes", "/%2F%2Fevil.example"],
    ["newline", "/student\nLocation: //evil"],
    ["tab", "/stu\tdent"],
    ["NUL", "/student\u0000"],
    ["over-long", `/student?q=${"x".repeat(2100)}`],
  ] as const) {
    test(`rejects ${name}`, () => {
      expect(validateReturnTo(input)).toBeUndefined();
    });
  }
});

test.describe("landing after sign-in", () => {
  test("a valid return path in the role's own panel is kept", () => {
    expect(landingPathFor("Student", "/student?tab=1")).toBe("/student?tab=1");
    expect(landingPathFor("SuperAdmin", "/admin/x")).toBe("/admin/x");
    expect(landingPathFor("AcademicAdmin", "/admin")).toBe("/admin");
    expect(landingPathFor("Marketing", "/marketing")).toBe("/marketing");
  });

  test("another role's panel or an unsafe path falls back to the role's home", () => {
    expect(landingPathFor("Student", "/admin")).toBe("/student");
    expect(landingPathFor("Marketing", "/student")).toBe("/marketing");
    expect(landingPathFor("AcademicAdmin", "//evil.example")).toBe("/admin");
    expect(landingPathFor("SuperAdmin", undefined)).toBe("/admin");
  });

  test("each role opens exactly one panel", () => {
    for (const role of ROLES) {
      const own = panelOf(role);
      expect(canAccessPanel(role, own)).toBe(true);
      expect(homePathFor(role)).toBe(`/${own}`);
      for (const other of ["student", "admin", "marketing"] as const) {
        if (other !== own) expect(canAccessPanel(role, other), `${role} ${other}`).toBe(false);
      }
    }
    expect(isRole("Teacher")).toBe(false);
    expect(isRole("superadmin")).toBe(false);
  });

  test("the signed-in URL carries the language (and the resume marker when asked)", () => {
    expect(signedInUrl("/student", "en")).toBe("/en/student");
    expect(signedInUrl("/student?tab=1", "bn", { resumed: true })).toBe(
      "/bn/student?tab=1&lp_resumed=1",
    );
  });

  test("login URLs carry only a validated return path", () => {
    expect(loginUrl("bn")).toBe("/bn/login");
    expect(loginUrl("en", "/admin?x=1")).toBe("/en/login?returnTo=%2Fadmin%3Fx%3D1");
    expect(loginUrl("en", "//evil.example")).toBe("/en/login");
    expect(loginUrl("bn", "/student", { resume: false })).toBe(
      "/bn/login?returnTo=%2Fstudent&resume=0",
    );
    expect(areaOf("/marketing?x")).toBe("marketing");
    expect(areaOf("/dev")).toBeUndefined();
  });
});
