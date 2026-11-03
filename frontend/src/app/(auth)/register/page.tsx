import type { Metadata } from "next";
import Link from "next/link";

import { FormField } from "@/components/shared/form-field";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { AuthCard } from "@/features/auth/components/auth-card";
import { AuthUnavailableNotice } from "@/features/auth/components/auth-unavailable-notice";

export const metadata: Metadata = {
  title: "Create account",
};

/*
 * Field set is provisional: the authentication module defines the real registration contract
 * (including class selection and referral attribution) and updates this form to match.
 */
export default function RegisterPage() {
  return (
    <AuthCard
      title="Create your account"
      description="Join to follow lessons, practise each topic and track your progress."
      footer={
        <p>
          Already have an account?{" "}
          <Link href="/login" className="font-medium text-primary hover:underline">
            Log in
          </Link>
        </p>
      }
    >
      <AuthUnavailableNotice />
      <form aria-label="Create account" noValidate>
        <fieldset disabled className="grid gap-4">
          <FormField id="fullName" label="Full name">
            {(control) => <Input autoComplete="name" {...control} />}
          </FormField>
          <FormField id="email" label="Email">
            {(control) => <Input type="email" autoComplete="email" {...control} />}
          </FormField>
          <FormField
            id="password"
            label="Password"
            description="Password requirements will be shown here."
          >
            {(control) => <Input type="password" autoComplete="new-password" {...control} />}
          </FormField>
          <Button type="submit" size="lg" className="w-full">
            Create account
          </Button>
        </fieldset>
      </form>
    </AuthCard>
  );
}
