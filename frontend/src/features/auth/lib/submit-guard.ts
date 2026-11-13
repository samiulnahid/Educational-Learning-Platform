"use client";

import { type FormEvent, useMemo, useRef } from "react";

export type SubmitGuard = {
  /**
   * Wraps a form's submit handler (e.g. React Hook Form's `handleSubmit(...)`): while a submission is in progress every
   * further submit event is ignored, synchronously, before validation or the request start. The caller releases it.
   */
  form: (
    handler: (event?: FormEvent<HTMLFormElement>) => Promise<void>,
  ) => (event: FormEvent<HTMLFormElement>) => void;
  /** Takes the guard for a non-form action (a button); `false` if a submission is already in progress. */
  acquire: () => boolean;
  /** Ends the submission (validation failed, or the request settled), so the user can try again. */
  release: () => void;
};

/**
 * A synchronous "one submission at a time" guard (S2.5, review L1). The fieldset is disabled only after React renders
 * the pending state, and validation is asynchronous, so two submit events in the same task (a double Enter, a script)
 * could otherwise both reach the API: with a single-use challenge, the second would end the step. A ref is set before
 * anything asynchronous happens; the disabled fieldset stays the visible state.
 */
export function useSubmitGuard(): SubmitGuard {
  const busy = useRef(false);
  return useMemo<SubmitGuard>(
    () => ({
      form: (handler) => (event) => {
        event.preventDefault();
        if (busy.current) return;
        busy.current = true;
        handler(event).catch(() => {
          busy.current = false;
        });
      },
      acquire: () => {
        if (busy.current) return false;
        busy.current = true;
        return true;
      },
      release: () => {
        busy.current = false;
      },
    }),
    [],
  );
}
