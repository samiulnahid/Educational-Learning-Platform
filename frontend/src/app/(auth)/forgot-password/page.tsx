import type { Metadata } from "next";
import Link from "next/link";

import { FormField } from "@/components/shared/form-field";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { AuthCard } from "@/features/auth/components/auth-card";
import { AuthUnavailableNotice } from "@/features/auth/components/auth-unavailable-notice";

export const metadata: Metadata = {
  title: "Forgot password",
};

export default function ForgotPasswordPage() {
  return (
    <AuthCard
      title="Forgot your password?"
      description="Enter your email and we'll send you a link to reset it."
      footer={
        <p>
          Remembered it?{" "}
          <Link href="/login" className="font-medium text-primary hover:underline">
            Back to log in
          </Link>
        </p>
      }
    >
      <AuthUnavailableNotice />
      <form aria-label="Request password reset" noValidate>
        <fieldset disabled className="grid gap-4">
          <FormField id="email" label="Email">
            {(control) => <Input type="email" autoComplete="email" {...control} />}
          </FormField>
          <Button type="submit" size="lg" className="w-full">
            Send reset link
          </Button>
        </fieldset>
      </form>
    </AuthCard>
  );
}
