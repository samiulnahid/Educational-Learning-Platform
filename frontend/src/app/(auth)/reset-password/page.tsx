import type { Metadata } from "next";
import Link from "next/link";

import { FormField } from "@/components/shared/form-field";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { AuthCard } from "@/features/auth/components/auth-card";
import { AuthUnavailableNotice } from "@/features/auth/components/auth-unavailable-notice";

export const metadata: Metadata = {
  title: "Reset password",
  robots: { index: false },
};

/* Reached from the reset email in the future; the reset token arrives as a URL parameter. */
export default function ResetPasswordPage() {
  return (
    <AuthCard
      title="Set a new password"
      description="Choose a new password for your account."
      footer={
        <p>
          <Link href="/login" className="font-medium text-primary hover:underline">
            Back to log in
          </Link>
        </p>
      }
    >
      <AuthUnavailableNotice />
      <form aria-label="Set a new password" noValidate>
        <fieldset disabled className="grid gap-4">
          <FormField id="password" label="New password">
            {(control) => <Input type="password" autoComplete="new-password" {...control} />}
          </FormField>
          <FormField id="confirmPassword" label="Confirm new password">
            {(control) => <Input type="password" autoComplete="new-password" {...control} />}
          </FormField>
          <Button type="submit" size="lg" className="w-full">
            Update password
          </Button>
        </fieldset>
      </form>
    </AuthCard>
  );
}
