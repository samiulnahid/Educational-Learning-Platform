import type { ReactNode } from "react";
import { cn } from "cn";

import { Label } from "@/components/ui/label";

/** Props to spread onto the field's control so it is labelled and described correctly. */
export type FormControlProps = {
  id: string;
  "aria-describedby"?: string;
  "aria-invalid"?: true;
  required?: boolean;
};

type FormFieldProps = {
  id: string;
  label: string;
  description?: ReactNode;
  /** Validation message; also marks the control as invalid. */
  error?: string;
  required?: boolean;
  className?: string;
  children: (control: FormControlProps) => ReactNode;
};

/**
 * Label + control + help text + error message, with the ARIA wiring done once.
 *
 * @example
 * <FormField id="email" label="Email" error={errors.email}>
 *   {(control) => <Input type="email" autoComplete="email" {...control} />}
 * </FormField>
 */
export function FormField({
  id,
  label,
  description,
  error,
  required,
  className,
  children,
}: FormFieldProps) {
  const descriptionId = description ? `${id}-description` : undefined;
  const errorId = error ? `${id}-error` : undefined;
  const describedBy = [descriptionId, errorId].filter(Boolean).join(" ") || undefined;

  return (
    <div className={cn("grid gap-2", className)}>
      <Label htmlFor={id}>
        {label}
        {required ? (
          <span className="text-destructive" aria-hidden="true">
            *
          </span>
        ) : null}
      </Label>
      {children({
        id,
        "aria-describedby": describedBy,
        "aria-invalid": error ? true : undefined,
        required,
      })}
      {description ? (
        <p id={descriptionId} className="text-sm text-muted-foreground">
          {description}
        </p>
      ) : null}
      {error ? (
        <p id={errorId} className="text-sm font-medium text-destructive">
          {error}
        </p>
      ) : null}
    </div>
  );
}
