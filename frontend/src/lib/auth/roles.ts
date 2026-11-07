/**
 * Business roles defined by the backend (Master Instruction Part 8). Marketing Layer 1/2 is a
 * profile attribute, not a role.
 *
 * The session's role decides which panel the frontend opens (S1.7b: `requirePanel`), purely for
 * navigation. The API remains the real security boundary: it authorizes every request itself.
 */
export const ROLES = ["SuperAdmin", "AcademicAdmin", "Marketing", "Student"] as const;

export type Role = (typeof ROLES)[number];

export const PANEL_AREAS = ["student", "admin", "marketing"] as const;

export type PanelArea = (typeof PANEL_AREAS)[number];

/** Which roles may open each authenticated panel. */
export const PANEL_ROLES: Record<PanelArea, readonly Role[]> = {
  student: ["Student"],
  admin: ["SuperAdmin", "AcademicAdmin"],
  marketing: ["Marketing"],
};

export function isRole(value: unknown): value is Role {
  return typeof value === "string" && (ROLES as readonly string[]).includes(value);
}

export function isPanelArea(value: unknown): value is PanelArea {
  return typeof value === "string" && (PANEL_AREAS as readonly string[]).includes(value);
}

export function canAccessPanel(role: Role, area: PanelArea): boolean {
  return PANEL_ROLES[area].includes(role);
}

/** The panel a role lands on: each role opens exactly one panel. */
export function panelOf(role: Role): PanelArea {
  return PANEL_AREAS.find((area) => canAccessPanel(role, area)) ?? "student";
}

/** The home path of a role's panel, e.g. `/admin` (unprefixed, like every panel URL). */
export function homePathFor(role: Role): `/${PanelArea}` {
  return `/${panelOf(role)}`;
}
