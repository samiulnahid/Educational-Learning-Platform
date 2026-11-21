import type {
  AccountDetail,
  AccountSummary,
  ClassAccessResponse,
} from "@/features/class-access/api";

/**
 * Pure helpers of the class-access editor (S4.4). They never decide access: the effective classes
 * come from the server (owner decision D-2); these only compare sets and pick explanation texts from
 * the account's stored fields.
 */

/** `classIds` in the canonical order of `ordered` (grade order); unknown ids are dropped. */
export function inOrder(classIds: Iterable<string>, ordered: readonly string[]): string[] {
  const set = new Set(classIds);
  return ordered.filter((classId) => set.has(classId));
}

/** The classes a save adds and removes, in the canonical order. */
export function diff(
  stored: readonly string[],
  selected: readonly string[],
  ordered: readonly string[],
): { added: string[]; removed: string[] } {
  const before = new Set(stored);
  const after = new Set(selected);
  return {
    added: ordered.filter((classId) => after.has(classId) && !before.has(classId)),
    removed: ordered.filter((classId) => before.has(classId) && !after.has(classId)),
  };
}

export function hasChanges(a: readonly string[], b: readonly string[]): boolean {
  const left = new Set(a);
  return left.size !== new Set(b).size || b.some((value) => !left.has(value));
}

/** Owner decision D-5: a save asks for confirmation only when it removes or revokes a class. */
export function needsConfirmation(stored: readonly string[], selected: readonly string[]): boolean {
  const after = new Set(selected);
  return stored.some((classId) => !after.has(classId));
}

/** Whether a Student save revokes the current primary class (it is then cleared by the server). */
export function revokesPrimaryClass(
  access: Pick<ClassAccessResponse, "student">,
  selected: readonly string[],
): boolean {
  const primary = access.student?.primaryClassId;
  return primary != null && !selected.includes(primary);
}

/**
 * Account facts the page shows next to the effective classes (message keys of
 * `classAccess.account.notes`). They explain, they do not decide: the server's `effectiveClassIds`
 * is the answer. Taken only from the account's stored fields:
 * - a status other than Active (a Suspended account with an ended suspension is usable again);
 * - a Student's unconfirmed email;
 * - a pending invitation (the account cannot sign in yet).
 */
export type AccountNote =
  | "suspended"
  | "suspendedUntil"
  | "suspensionEnded"
  | "blocked"
  | "disabled"
  | "emailUnconfirmed"
  | "invitationPending";

export function accountNotes(
  account: Pick<
    AccountSummary | AccountDetail,
    "role" | "status" | "suspendedUntil" | "emailConfirmed" | "invitationPending"
  >,
  now: Date,
): AccountNote[] {
  const notes: AccountNote[] = [];
  if (account.status === "Suspended") {
    const until = account.suspendedUntil ? new Date(account.suspendedUntil) : undefined;
    notes.push(!until ? "suspended" : until <= now ? "suspensionEnded" : "suspendedUntil");
  } else if (account.status === "Blocked") {
    notes.push("blocked");
  } else if (account.status === "Disabled") {
    notes.push("disabled");
  }
  if (account.invitationPending) notes.push("invitationPending");
  else if (account.role === "Student" && !account.emailConfirmed) notes.push("emailUnconfirmed");
  return notes;
}

/**
 * How the page labels the server's effective classes (S4.4 review follow-ups M1, L1). It never changes
 * them: `effectiveClassIds` stays the server's answer (the S4.2 class scope). It only avoids saying
 * "can use now" for an account that cannot sign in at the moment:
 * - a pending invitation (no password yet): the classes apply once it signs in;
 * - a sign-in lockout that has not ended (`lockedOutUntil` in the future): they apply again after it;
 * - both at once: after the invitation is accepted and the lockout has ended.
 * Times are compared as instants (`Date`), as the other account notes.
 */
export type EffectiveLabel =
  | "effective"
  | "effectiveAfterSignIn"
  | "effectiveAfterLockout"
  | "effectiveAfterInvitationAndLockout";

export function isLockedOut(account: Pick<AccountDetail, "lockedOutUntil">, now: Date): boolean {
  return account.lockedOutUntil != null && new Date(account.lockedOutUntil) > now;
}

export function effectiveLabel(
  account: Pick<AccountDetail, "invitationPending" | "lockedOutUntil">,
  now: Date,
): EffectiveLabel {
  const locked = isLockedOut(account, now);
  if (account.invitationPending && locked) return "effectiveAfterInvitationAndLockout";
  if (account.invitationPending) return "effectiveAfterSignIn";
  if (locked) return "effectiveAfterLockout";
  return "effective";
}
