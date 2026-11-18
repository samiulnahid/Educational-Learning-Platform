"use client";

import { useState } from "react";
import { useTranslations } from "next-intl";
import { useForm, useWatch } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";

import { FormField } from "@/components/shared/form-field";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { type NodeDetail, SUBJECT_GROUPS, type SubjectGroup } from "@/features/academic/api";
import { academicErrorMessage } from "@/features/academic/labels";
import { useUpdateSubject } from "@/features/academic/queries";
import {
  createSubjectSettingsSchema,
  type SubjectSettingsValues,
} from "@/features/academic/schemas";
import { isApiError } from "@/lib/api/errors";

/**
 * Whether the subject's class has groups (Classes 9–12), or why that is not known yet. The API
 * replaces the whole group set on every save, so the form saves only once this is known (review M1):
 * otherwise a save would send no groups and erase the subject's existing ones.
 */
export type GroupSupport = boolean | "loading" | "error";

/**
 * A subject's code and groups (L1.2a). The class and the edition never change. Groups exist only for
 * Classes 9–12; none means the subject is common to every group of its class. Archived subjects are
 * read-only. The save sends the subject's version: a change made elsewhere is refused (409). Until
 * the class is known, nothing can be saved.
 */
export function SubjectSettingsForm({
  detail,
  groupSupport,
  onRetryClass,
}: {
  detail: NodeDetail;
  groupSupport: GroupSupport;
  onRetryClass: () => void;
}) {
  const t = useTranslations("academic");
  const tValidation = useTranslations("academic.validation");
  const tApi = useTranslations("common.apiErrors");
  const node = detail.node;
  const classKnown = typeof groupSupport === "boolean";
  const supportsGroups = groupSupport === true;
  const readOnly = node.status === "Archived";
  const locked = readOnly || !classKnown;
  const update = useUpdateSubject();
  const [message, setMessage] = useState<{ tone: "success" | "error"; text: string }>();
  const current = { code: node.code ?? "", groups: node.groups };
  const form = useForm<SubjectSettingsValues, unknown, { code: string; groups: string[] }>({
    resolver: zodResolver(createSubjectSettingsSchema((key) => tValidation(key))),
    defaultValues: current,
    values: current,
    resetOptions: { keepDirtyValues: true },
  });
  const selectedGroups = useWatch({ control: form.control, name: "groups" });

  const submit = form.handleSubmit(async (values) => {
    // Never a save while the class is unknown: it would send no groups (review M1).
    if (!classKnown) return;
    setMessage(undefined);
    try {
      await update.mutateAsync({
        id: node.id,
        code: values.code,
        groups: supportsGroups ? (values.groups as SubjectGroup[]) : [],
        version: node.version,
      });
      setMessage({ tone: "success", text: t("settings.saved") });
    } catch (error) {
      if (isApiError(error) && error.fieldErrors.code?.[0])
        form.setError("code", { message: error.fieldErrors.code[0] });
      setMessage({ tone: "error", text: academicErrorMessage(error, t, (key) => tApi(key)) });
    }
  });

  return (
    <form
      noValidate
      onSubmit={submit}
      aria-labelledby="settings-heading"
      className="grid gap-4 rounded-xl border bg-card p-4 sm:p-6"
    >
      <h2 id="settings-heading" className="text-lg font-semibold">
        {t("settings.title")}
      </h2>
      <FormField
        id="settings-code"
        label={t("create.code")}
        description={t("create.codeDescription")}
        error={form.formState.errors.code?.message}
        required
      >
        {(control) => (
          <Input
            {...control}
            {...form.register("code")}
            lang="en"
            translate="no"
            disabled={locked}
            maxLength={30}
          />
        )}
      </FormField>
      {supportsGroups ? (
        <fieldset className="grid gap-2" disabled={readOnly}>
          <legend className="text-sm font-medium">{t("create.groups")}</legend>
          <p className="text-sm text-muted-foreground">{t("create.groupsDescription")}</p>
          {SUBJECT_GROUPS.map((group) => (
            <label key={group} className="flex items-center gap-2 text-sm">
              <Checkbox
                disabled={readOnly}
                checked={selectedGroups.includes(group)}
                onCheckedChange={(checked) => {
                  const values = form.getValues("groups");
                  form.setValue(
                    "groups",
                    checked ? [...values, group] : values.filter((value) => value !== group),
                    {
                      shouldDirty: true,
                    },
                  );
                }}
              />
              {t(`groups.${group}`)}
            </label>
          ))}
        </fieldset>
      ) : groupSupport === false ? (
        <p className="text-sm text-muted-foreground">{t("settings.noGroups")}</p>
      ) : groupSupport === "loading" ? (
        <p role="status" className="text-sm text-muted-foreground">
          {t("settings.classLoading")}
        </p>
      ) : (
        <Alert variant="warning" role="alert">
          <AlertDescription className="grid gap-2">
            <span>{t("settings.classLoadError")}</span>
            <span>
              <Button
                type="button"
                variant="outline"
                size="sm"
                onClick={onRetryClass}
                className="focus-visible:ring-ring"
              >
                {t("settings.classRetry")}
              </Button>
            </span>
          </AlertDescription>
        </Alert>
      )}
      {message ? (
        <Alert
          variant={message.tone === "success" ? "success" : "destructive"}
          role={message.tone === "success" ? "status" : "alert"}
        >
          <AlertDescription>{message.text}</AlertDescription>
        </Alert>
      ) : null}
      {readOnly ? (
        <p className="text-sm text-muted-foreground">{t("translations.archivedReadOnly")}</p>
      ) : (
        <div>
          <Button
            type="submit"
            disabled={update.isPending || !classKnown}
            className="focus-visible:ring-ring"
          >
            {t("settings.save")}
          </Button>
        </div>
      )}
    </form>
  );
}
