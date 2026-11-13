/**
 * Options for mutations whose variables or results are secrets: passwords, TOTP codes, recovery codes, the TOTP secret
 * and its provisioning URI (S2.5, review M1).
 *
 * TanStack Query keeps a mutation (with `state.variables` and `state.data`) in its MutationCache while an observer
 * (a mounted `useMutation`) still points at it, and for `gcTime` (5 minutes by default) once none does. `gcTime: 0`
 * removes it as soon as no observer is left and it has settled; the components additionally call `reset()` as soon as
 * the value has been consumed, which detaches the observer, so the mutation is removed while the component is still
 * mounted. Unmounting (cancel, leaving the page) detaches it as well.
 */
export const SENSITIVE_MUTATION = { gcTime: 0 } as const;
