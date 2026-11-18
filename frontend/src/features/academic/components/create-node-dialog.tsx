"use client";

import { useState } from "react";
import { PlusIcon } from "lucide-react";
import { useTranslations } from "next-intl";
import { useForm, useWatch } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";

import { FormField } from "@/components/shared/form-field";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import {
  type NodeKind,
  SUBJECT_GROUPS,
  type SubjectGroup,
  type TranslationInput,
} from "@/features/academic/api";
import { academicErrorMessage } from "@/features/academic/labels";
import { useCreateChild, useCreateSubject } from "@/features/academic/queries";
import {
  createNodeSchema,
  type NodeFormOutput,
  type NodeFormValues,
} from "@/features/academic/schemas";
import { isApiError } from "@/lib/api/errors";

const EMPTY: NodeFormValues = {
  code: "",
  groups: [],
  bnName: "",
  bnDescription: "",
  enName: "",
  enDescription: "",
};

export type CreateTarget =
  | { kind: "Subject"; classId: string; editionId: string; supportsGroups: boolean }
  | { kind: Exclude<NodeKind, "Subject">; parentKind: NodeKind; parentId: string };

/**
 * Creates a Draft item at the end of its parent's list (L1.3). The Bangla name is required (the
 * edition's primary language and the platform default, needed to publish); English is optional.
 * Subjects also take a code and, for Classes 9–12, groups (none: common to every group). The API
 * decides: its refusals (taken code, archived parent, the 100-item limit) are shown in the dialog,
 * and its field errors next to the fields.
 */
export function CreateNodeDialog({
  target,
  onCreated,
}: {
  target: CreateTarget;
  onCreated: (name: string) => void;
}) {
  const t = useTranslations("academic");
  const tKinds = useTranslations("academic.kinds");
  const tValidation = useTranslations("academic.validation");
  const tApi = useTranslations("common.apiErrors");
  const [open, setOpen] = useState(false);
  const isSubject = target.kind === "Subject";
  const form = useForm<NodeFormValues, unknown, NodeFormOutput>({
    resolver: zodResolver(createNodeSchema((key) => tValidation(key), isSubject)),
    defaultValues: EMPTY,
  });
  const selectedGroups = useWatch({ control: form.control, name: "groups" });
  const createSubject = useCreateSubject();
  const createChild = useCreateChild();
  const mutation = isSubject ? createSubject : createChild;
  const [failure, setFailure] = useState<string>();
  const kindLabel = tKinds(target.kind);
  const errors = form.formState.errors;

  const submit = form.handleSubmit(async (values) => {
    setFailure(undefined);
    const translations: TranslationInput[] = [
      { languageCode: "bn", name: values.bnName, description: values.bnDescription || null },
      ...(values.enName
        ? [{ languageCode: "en", name: values.enName, description: values.enDescription || null }]
        : []),
    ];
    try {
      if (target.kind === "Subject") {
        await createSubject.mutateAsync({
          classId: target.classId,
          input: {
            editionId: target.editionId,
            code: values.code ?? "",
            groups: target.supportsGroups ? (values.groups as SubjectGroup[]) : [],
            translations,
          },
        });
      } else {
        await createChild.mutateAsync({
          parentKind: target.parentKind,
          parentId: target.parentId,
          translations,
        });
      }
      onCreated(values.bnName);
      form.reset(EMPTY);
      setOpen(false);
    } catch (error) {
      if (isApiError(error) && error.isValidationError) {
        const fields: Record<string, keyof NodeFormValues> = {
          code: "code",
          groups: "groups",
          translations: "bnName",
        };
        for (const [field, messages] of Object.entries(error.fieldErrors)) {
          const name = fields[field.split(/[.[]/)[0] ?? ""];
          if (name) form.setError(name, { message: messages[0] });
        }
      }
      setFailure(academicErrorMessage(error, t, (key) => tApi(key)));
    }
  });

  return (
    <Dialog
      open={open}
      onOpenChange={(next) => {
        setOpen(next);
        if (!next) {
          form.reset(EMPTY);
          setFailure(undefined);
        }
      }}
    >
      <DialogTrigger asChild>
        <Button type="button" className="focus-visible:ring-ring">
          <PlusIcon data-icon="inline-start" aria-hidden="true" />
          {t("create.add", { kind: kindLabel })}
        </Button>
      </DialogTrigger>
      <DialogContent
        closeLabel={t("actions.close")}
        className="max-h-[90dvh] overflow-y-auto sm:max-w-lg"
      >
        <DialogHeader>
          <DialogTitle>{t("create.title", { kind: kindLabel })}</DialogTitle>
          <DialogDescription>{t("create.description")}</DialogDescription>
        </DialogHeader>
        <form
          noValidate
          onSubmit={submit}
          aria-label={t("create.title", { kind: kindLabel })}
          className="grid gap-4"
        >
          {isSubject ? (
            <FormField
              id="create-code"
              label={t("create.code")}
              description={t("create.codeDescription")}
              error={errors.code?.message}
              required
            >
              {(control) => (
                <Input
                  {...control}
                  {...form.register("code")}
                  autoComplete="off"
                  lang="en"
                  translate="no"
                  maxLength={30}
                />
              )}
            </FormField>
          ) : null}
          {target.kind === "Subject" && target.supportsGroups ? (
            <fieldset className="grid gap-2">
              <legend className="text-sm font-medium">{t("create.groups")}</legend>
              <p className="text-sm text-muted-foreground">{t("create.groupsDescription")}</p>
              {SUBJECT_GROUPS.map((group) => (
                <label key={group} className="flex items-center gap-2 text-sm">
                  <Checkbox
                    checked={selectedGroups.includes(group)}
                    onCheckedChange={(checked) => {
                      const current = form.getValues("groups");
                      form.setValue(
                        "groups",
                        checked ? [...current, group] : current.filter((value) => value !== group),
                      );
                    }}
                  />
                  {t(`groups.${group}`)}
                </label>
              ))}
            </fieldset>
          ) : null}
          <FormField
            id="create-bn-name"
            label={t("create.bnName")}
            error={errors.bnName?.message}
            required
          >
            {(control) => <Input {...control} {...form.register("bnName")} lang="bn" />}
          </FormField>
          <FormField
            id="create-bn-description"
            label={t("create.bnDescription")}
            error={errors.bnDescription?.message}
          >
            {(control) => (
              <Textarea {...control} {...form.register("bnDescription")} lang="bn" rows={2} />
            )}
          </FormField>
          <FormField
            id="create-en-name"
            label={t("create.enName")}
            description={t("create.enOptional")}
            error={errors.enName?.message}
          >
            {(control) => <Input {...control} {...form.register("enName")} lang="en" />}
          </FormField>
          <FormField
            id="create-en-description"
            label={t("create.enDescription")}
            error={errors.enDescription?.message}
          >
            {(control) => (
              <Textarea {...control} {...form.register("enDescription")} lang="en" rows={2} />
            )}
          </FormField>
          {failure ? (
            <Alert variant="destructive" role="alert">
              <AlertDescription>{failure}</AlertDescription>
            </Alert>
          ) : null}
          <DialogFooter>
            <Button type="submit" disabled={mutation.isPending} className="focus-visible:ring-ring">
              {mutation.isPending ? t("create.submitting") : t("create.submit")}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
