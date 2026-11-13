"use client";

import { useMemo } from "react";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { FilterXIcon, SearchIcon } from "lucide-react";
import { useTranslations } from "next-intl";
import { cn } from "cn";

import { FormField } from "@/components/shared/form-field";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import {
  AUDIT_ACTIONS,
  AUDIT_ENTITY_TYPES,
  AUDIT_OUTCOMES,
  auditMessageKey,
} from "@/features/audit/labels";
import {
  type AuditFilterValues,
  createAuditFilterSchema,
  type DateFilterField,
  EMPTY_AUDIT_FILTERS,
  ENTITY_ID_MAX_LENGTH,
  unreadableDateFields,
} from "@/features/audit/schemas";

/**
 * The filter form of the audit log (S2.4): action, outcome, user id, affected item type and id, and
 * a UTC date range. Validated like the API (decision D4) before anything is sent; the filters apply
 * only when submitted. Native `<select>`s: keyboard and screen-reader behaviour of the platform.
 * Full-strength focus rings, as on Roles & Permissions (S2.2d).
 */

/** Shares the look of `Input`; used for the form's choices. */
const SELECT_CLASS =
  "h-8 w-full min-w-0 rounded-lg border border-input bg-background px-2 py-1 text-base outline-none focus-visible:border-ring focus-visible:ring-3 focus-visible:ring-ring aria-invalid:border-destructive md:text-sm dark:bg-input/30";
const FOCUS = "focus-visible:ring-ring";

const DATE_INPUT_IDS: Record<DateFilterField, string> = {
  from: "audit-filter-from",
  to: "audit-filter-to",
};

type AuditFiltersProps = {
  /** The filters in effect, so the form shows them after a reset. */
  applied: AuditFilterValues;
  onApply: (values: AuditFilterValues) => void;
  onClear: () => void;
};

function dateInput(field: DateFilterField): HTMLInputElement | null {
  const element = document.getElementById(DATE_INPUT_IDS[field]);
  return element instanceof HTMLInputElement ? element : null;
}

export function AuditFilters({ applied, onApply, onClear }: AuditFiltersProps) {
  const t = useTranslations("audit.filters");
  const tValidation = useTranslations("audit.validation");
  const tActions = useTranslations("audit.actions");
  const tOutcomes = useTranslations("audit.outcomes");
  const tTypes = useTranslations("audit.entityTypes");
  const schema = useMemo(() => createAuditFilterSchema((key) => tValidation(key)), [tValidation]);
  const form = useForm<AuditFilterValues>({
    resolver: zodResolver(schema),
    defaultValues: applied,
    values: applied,
  });
  const { errors } = form.formState;

  /**
   * Date fields the browser could not read (C2): marked with the `dateInvalid` message, the first one
   * focused. Returns whether there were any, so nothing is applied then.
   */
  const reportUnreadableDates = () => {
    const unreadable = unreadableDateFields({
      from: dateInput("from")?.validity,
      to: dateInput("to")?.validity,
    });
    for (const field of unreadable) {
      form.setError(field, { message: tValidation("dateInvalid") });
    }
    if (unreadable[0]) dateInput(unreadable[0])?.focus();
    return unreadable.length > 0;
  };

  const actionOptions = useMemo(
    () =>
      AUDIT_ACTIONS.map((code) => ({ code, label: tActions(auditMessageKey(code)) })).sort((a, b) =>
        a.label.localeCompare(b.label),
      ),
    [tActions],
  );

  return (
    <form
      aria-label={t("formLabel")}
      noValidate
      onSubmit={form.handleSubmit(
        (values) => {
          if (!reportUnreadableDates()) onApply(values);
        },
        () => {
          reportUnreadableDates();
        },
      )}
      className="grid gap-4 rounded-xl border bg-card p-4 sm:p-6"
    >
      <h2 className="text-base font-semibold">{t("title")}</h2>
      <div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-4">
        <FormField id="audit-filter-action" label={t("action")}>
          {(control) => (
            <select {...control} {...form.register("action")} className={SELECT_CLASS}>
              <option value="">{t("actionAll")}</option>
              {actionOptions.map(({ code, label }) => (
                <option key={code} value={code}>
                  {label}
                </option>
              ))}
            </select>
          )}
        </FormField>
        <FormField id="audit-filter-outcome" label={t("outcome")}>
          {(control) => (
            <select {...control} {...form.register("outcome")} className={SELECT_CLASS}>
              <option value="">{t("outcomeAll")}</option>
              {AUDIT_OUTCOMES.map((outcome) => (
                <option key={outcome} value={outcome}>
                  {tOutcomes(outcome)}
                </option>
              ))}
            </select>
          )}
        </FormField>
        <FormField
          id="audit-filter-actor"
          label={t("actor")}
          description={t("actorDescription")}
          error={errors.actorUserId?.message}
          className="sm:col-span-2"
        >
          {(control) => (
            <Input
              {...control}
              {...form.register("actorUserId")}
              autoComplete="off"
              spellCheck={false}
              translate="no"
              className={cn("font-mono", FOCUS)}
            />
          )}
        </FormField>
        <FormField id="audit-filter-entity-type" label={t("entityType")}>
          {(control) => (
            <select {...control} {...form.register("entityType")} className={SELECT_CLASS}>
              <option value="">{t("entityTypeAll")}</option>
              {AUDIT_ENTITY_TYPES.map((type) => (
                <option key={type} value={type}>
                  {tTypes(type)}
                </option>
              ))}
            </select>
          )}
        </FormField>
        <FormField
          id="audit-filter-entity-id"
          label={t("entityId")}
          description={t("entityIdDescription")}
          error={errors.entityId?.message}
        >
          {(control) => (
            <Input
              {...control}
              {...form.register("entityId")}
              maxLength={ENTITY_ID_MAX_LENGTH}
              autoComplete="off"
              spellCheck={false}
              translate="no"
              className={cn("font-mono", FOCUS)}
            />
          )}
        </FormField>
        <FormField
          id="audit-filter-from"
          label={t("from")}
          description={t("dateDescription")}
          error={errors.from?.message}
        >
          {(control) => (
            <Input {...control} {...form.register("from")} type="date" className={FOCUS} />
          )}
        </FormField>
        <FormField
          id="audit-filter-to"
          label={t("to")}
          description={t("dateDescription")}
          error={errors.to?.message}
        >
          {(control) => (
            <Input {...control} {...form.register("to")} type="date" className={FOCUS} />
          )}
        </FormField>
      </div>
      <div className="flex flex-wrap gap-2">
        <Button type="submit" className={FOCUS}>
          <SearchIcon data-icon="inline-start" aria-hidden="true" />
          {t("apply")}
        </Button>
        <Button
          type="button"
          variant="outline"
          className={FOCUS}
          onClick={() => {
            form.reset(EMPTY_AUDIT_FILTERS);
            onClear();
          }}
        >
          <FilterXIcon data-icon="inline-start" aria-hidden="true" />
          {t("clear")}
        </Button>
      </div>
    </form>
  );
}
