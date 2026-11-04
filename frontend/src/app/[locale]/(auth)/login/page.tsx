import type { Metadata } from "next";
import Link from "next/link";

import { FormField } from "@/components/shared/form-field";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { AuthCard } from "@/features/auth/components/auth-card";
import { AuthUnavailableNotice } from "@/features/auth/components/auth-unavailable-notice";

export const metadata: Metadata = {
  title: "Log in",
};

export default function LoginPage() {
  return (
    <AuthCard
      title="Log in"
      description="Welcome back. Log in to continue learning."
      footer={
        <p>
          New here?{" "}
          <Link href="/register" className="font-medium text-primary hover:underline">
            Create an account
          </Link>
        </p>
      }
    >
      <AuthUnavailableNotice />
      <form aria-label="Log in" noValidate>
        <fieldset disabled className="grid gap-4">
          <FormField id="email" label="Email">
            {(control) => <Input type="email" autoComplete="email" {...control} />}
          </FormField>
          <FormField id="password" label="Password">
            {(control) => <Input type="password" autoComplete="current-password" {...control} />}
          </FormField>
          <div className="flex items-center justify-between gap-4">
            <div className="flex items-center gap-2">
              <Checkbox id="remember" />
              <Label htmlFor="remember">Remember me</Label>
            </div>
            <Link
              href="/forgot-password"
              className="text-sm font-medium text-primary hover:underline"
            >
              Forgot password?
            </Link>
          </div>
          <Button type="submit" size="lg" className="w-full">
            Log in
          </Button>
        </fieldset>
      </form>
    </AuthCard>
  );
}
