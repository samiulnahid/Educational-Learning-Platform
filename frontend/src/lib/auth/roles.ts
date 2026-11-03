/**
 * Business roles defined by the backend (Master Instruction Part 8). Marketing Layer 1/2 is a
 * profile attribute, not a role.
 *
 * Integration point only: nothing is enforced on the frontend yet. From the authentication
 * module onward the session's role decides which panel a user may open, and the API remains the
 * real security boundary.
 */
export const ROLES = ["SuperAdmin", "AcademicAdmin", "Marketing", "Student"] as const;

export type Role = (typeof ROLES)[number];

export type PanelArea = "student" | "admin" | "marketing";

/** Which roles may open each authenticated panel. */
export const PANEL_ROLES: Record<PanelArea, readonly Role[]> = {
  student: ["Student"],
  admin: ["SuperAdmin", "AcademicAdmin"],
  marketing: ["Marketing"],
};

export function canAccessPanel(role: Role, area: PanelArea): boolean {
  return PANEL_ROLES[area].includes(role);
}
