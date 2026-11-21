"use client";

import { useId, useState } from "react";
import { useTranslations } from "next-intl";
import { ChevronLeftIcon, ChevronRightIcon, SearchIcon, UsersRoundIcon } from "lucide-react";
import { cn } from "cn";

import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { FormField } from "@/components/shared/form-field";
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import {
  type AccountQuery,
  type AccountSummary,
  MANAGED_ROLES,
  type ManagedRole,
  SEARCH_MAX_LENGTH,
} from "@/features/class-access/api";
import { useAccounts } from "@/features/class-access/queries";
import { getUserFacingMessage } from "@/lib/api/errors";

/** Shares the look of `Input`; a native `<select>` keeps the platform's keyboard and screen-reader behaviour. */
const SELECT_CLASS =
  "h-8 w-full min-w-0 rounded-lg border border-input bg-background px-2 py-1 text-base outline-none focus-visible:border-ring focus-visible:ring-3 focus-visible:ring-ring md:text-sm dark:bg-input/30";
const FOCUS = "focus-visible:ring-ring";

/**
 * Finding an account (S4.4): one role at a time (AcademicAdmin, Marketing or Student; SuperAdmin has
 * every class and is never offered), an optional search by name or email (applied on submit, at most
 * 100 characters, as the API), newest first, 20 per page. The list comes from `GET /api/v1/users`;
 * which accounts exist and what they hold is the server's answer.
 */
export function AccountPicker({
  selectedId,
  onSelect,
}: {
  selectedId?: string;
  onSelect: (account: AccountSummary) => void;
}) {
  const t = useTranslations("classAccess");
  const tApi = useTranslations("common.apiErrors");
  const searchId = useId();
  const roleId = useId();
  const listId = useId();
  const [query, setQuery] = useState<AccountQuery>({
    role: "AcademicAdmin",
    search: "",
    page: 1,
  });
  const [draft, setDraft] = useState("");
  const [searchError, setSearchError] = useState<string>();
  const accounts = useAccounts(query);
  const page = accounts.data;

  return (
    <section aria-labelledby={`${listId}-title`} className="grid min-w-0 content-start gap-4">
      <h2 id={`${listId}-title`} className="text-lg font-semibold">
        {t("picker.title")}
      </h2>
      <form
        role="search"
        noValidate
        className="grid gap-3"
        onSubmit={(event) => {
          event.preventDefault();
          if (draft.trim().length > SEARCH_MAX_LENGTH) {
            setSearchError(t("picker.searchTooLong", { max: SEARCH_MAX_LENGTH }));
            return;
          }
          setSearchError(undefined);
          setQuery((current) => ({ ...current, search: draft.trim(), page: 1 }));
        }}
      >
        <FormField id={roleId} label={t("picker.roleLabel")}>
          {(control) => (
            <select
              {...control}
              className={SELECT_CLASS}
              value={query.role}
              onChange={(event) =>
                setQuery((current) => ({
                  ...current,
                  role: event.target.value as ManagedRole,
                  page: 1,
                }))
              }
            >
              {MANAGED_ROLES.map((role) => (
                <option key={role} value={role}>
                  {t(`roles.${role}`)}
                </option>
              ))}
            </select>
          )}
        </FormField>
        <FormField
          id={searchId}
          label={t("picker.searchLabel")}
          description={t("picker.searchHint", { max: SEARCH_MAX_LENGTH })}
          error={searchError}
        >
          {(control) => (
            <div className="flex gap-2">
              <Input
                {...control}
                type="search"
                autoComplete="off"
                value={draft}
                onChange={(event) => setDraft(event.target.value)}
                className={FOCUS}
              />
              <Button type="submit" variant="outline" className={FOCUS}>
                <SearchIcon aria-hidden="true" />
                {t("picker.search")}
              </Button>
            </div>
          )}
        </FormField>
      </form>

      {accounts.isError && !page ? (
        <ErrorState
          headingLevel="h3"
          title={t("picker.loadErrorTitle")}
          message={getUserFacingMessage(accounts.error, (key) => tApi(key))}
          onRetry={() => void accounts.refetch()}
        />
      ) : !page ? (
        <LoadingSkeleton variant="list" count={4} label={t("picker.loading")} />
      ) : page.items.length === 0 ? (
        <EmptyState
          headingLevel="h3"
          icon={UsersRoundIcon}
          title={t("picker.emptyTitle")}
          description={t("picker.emptyDescription")}
        />
      ) : (
        <div className="grid gap-3" aria-busy={accounts.isFetching || undefined}>
          <p role="status" className="text-sm text-muted-foreground">
            {t("picker.summary", { count: page.totalCount })}
          </p>
          <ul aria-label={t("picker.resultsLabel")} className="grid gap-2">
            {page.items.map((account) => {
              const selected = account.id === selectedId;
              return (
                <li key={account.id}>
                  <button
                    type="button"
                    aria-pressed={selected}
                    onClick={() => onSelect(account)}
                    className={cn(
                      "grid w-full min-w-0 gap-1 rounded-lg border p-3 text-start transition-colors outline-none hover:bg-muted focus-visible:ring-3 focus-visible:ring-ring",
                      selected && "border-primary bg-primary/5",
                    )}
                  >
                    <span className="flex flex-wrap items-center gap-2">
                      <span className="font-medium break-words">{account.fullName}</span>
                      {selected ? <Badge variant="default">{t("picker.selected")}</Badge> : null}
                    </span>
                    <span className="text-sm break-all text-muted-foreground">{account.email}</span>
                    <AccountBadges account={account} />
                  </button>
                </li>
              );
            })}
          </ul>
          {page.totalPages > 1 ? (
            <nav
              aria-label={t("picker.pagination")}
              className="flex flex-wrap items-center justify-between gap-2"
            >
              <Button
                type="button"
                variant="outline"
                size="sm"
                className={FOCUS}
                disabled={query.page <= 1}
                onClick={() => setQuery((current) => ({ ...current, page: current.page - 1 }))}
              >
                <ChevronLeftIcon aria-hidden="true" />
                {t("picker.previous")}
              </Button>
              <span className="text-sm text-muted-foreground">
                {t("picker.pageStatus", { page: page.page, pages: page.totalPages })}
              </span>
              <Button
                type="button"
                variant="outline"
                size="sm"
                className={FOCUS}
                disabled={query.page >= page.totalPages}
                onClick={() => setQuery((current) => ({ ...current, page: current.page + 1 }))}
              >
                {t("picker.next")}
                <ChevronRightIcon aria-hidden="true" />
              </Button>
            </nav>
          ) : null}
        </div>
      )}
    </section>
  );
}

/** The account's role and stored state, as the server reports them (never an access decision). */
export function AccountBadges({
  account,
}: {
  account: Pick<AccountSummary, "role" | "status" | "emailConfirmed" | "invitationPending">;
}) {
  const t = useTranslations("classAccess");
  const role = MANAGED_ROLES.find((entry) => entry === account.role);
  return (
    <span className="flex flex-wrap gap-1.5">
      {role ? <Badge variant="outline">{t(`roles.${role}`)}</Badge> : null}
      <Badge variant={account.status === "Active" ? "outline" : "warning"}>
        {t(`statuses.${account.status as "Active" | "Suspended" | "Blocked" | "Disabled"}`)}
      </Badge>
      {account.invitationPending ? (
        <Badge variant="info">{t("account.invitationPendingBadge")}</Badge>
      ) : account.role === "Student" && !account.emailConfirmed ? (
        <Badge variant="warning">{t("account.emailUnconfirmedBadge")}</Badge>
      ) : null}
    </span>
  );
}
