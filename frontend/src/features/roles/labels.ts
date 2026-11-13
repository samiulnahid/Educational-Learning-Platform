/**
 * Message keys for the API's stable identifiers (decision R2: labels come from the `bn`/`en`
 * catalogs, keyed by the code, never from the database description). Dots and hyphens would nest or
 * break keys, so `users.manage-status` becomes `users_manage_status` under `roles.permissions`.
 *
 * Components fall back to the identifier itself (marked `translate="no"`, `lang="en"`) when a key is
 * missing, for example a catalog entry newer than this frontend.
 */
export function permissionMessageKey(code: string): string {
  return code.replace(/[^A-Za-z0-9]/g, "_");
}
