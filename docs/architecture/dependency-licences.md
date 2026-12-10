# Dependency licence record

Owner decision of 2026-12-04 (G1-18): LGPLv3 is "conditionally accepted for the current hosted SaaS model, subject to
preserving licence notices and completing the dependency licence record". The conditions are:

- licence notices are preserved (done for the five packages below: `THIRD-PARTY-NOTICES.md`);
- the dependency licence record is **completed**. **This condition is OPEN.** The record below is **partial**: it
  covers only the five packages G1 S4b-1 added.

> **Gate.** Until the full inventory (every backend NuGet package, direct and transitive, and every frontend npm
> package) is recorded and reviewed, the G1-18 acceptance remains conditional, and **no production deployment** that
> includes these packages may proceed. Recorded as an open condition in PROJECT_STATUS and NEXT_STEPS (review finding
> M3).

Any future distribution of binaries (self-hosted, on-premises, appliance) needs a **separate licence-compliance review**
before it happens. This record is an engineering inventory, **not legal advice and not a compliance claim**.

## 1. Background jobs (G1 S4b-1, recorded 2026-12-04): PARTIAL inventory, five packages only

Every value comes from the package itself, in the local NuGet cache: the `.nuspec` `<license>` element and the
licence files in the package. Nothing is inferred.

| Package | Version | How referenced | Licence (from the package) | Licence files in the package | Ships in |
|---|---|---|---|---|---|
| Hangfire.Core | 1.8.25 | Direct, `LearningPlatform.Infrastructure` | `LICENSE.md`: multi-licensed, LGPL v3 "or (at your option) any later version", or a paid commercial licence (not used) | `LICENSE.md`, `COPYING`, `COPYING.LESSER`, `LICENSE_STANDARD`, `LICENSE_ROYALTYFREE`, `NOTICES` | Worker, API (unused) |
| Hangfire.NetCore | 1.8.25 | Direct, `LearningPlatform.Infrastructure` | Same as Hangfire.Core | Same set | Worker, API (unused) |
| Hangfire.PostgreSql | 1.20.13 | Direct, `LearningPlatform.Infrastructure` | `LICENSE.md`: "licensed under the terms of the LGPLv3 license"; no "or later" wording, so recorded as LGPL-3.0 | `LICENSE.md` only (it refers to `COPYING.LESSER` "distributed with the source code", which is **not** in the package) | Worker, API (unused) |
| Dapper | 2.0.123 | Transitive, through Hangfire.PostgreSql | `Apache-2.0` (SPDX expression) | none in the package | Worker, API (unused) |
| Newtonsoft.Json | 13.0.4 | Direct, `LearningPlatform.Infrastructure` (lifts Hangfire.Core's floor of 11.0.1, advisory GHSA-5crp-9r3c-p9vr) | `MIT` (SPDX expression) | `LICENSE.md` | Worker, API (unused); also already pulled in at design time by EF Core tooling |

**Use.** All five are used unmodified, as published. They are loaded by dynamic linking (.NET assembly loading), and
no source is copied into this repository. The only exception is the Hangfire.PostgreSql installer SQL. It is reproduced
in `database/scripts/hangfire/install-hangfire-schema-v23.sql` with provenance and hashes (see that folder's README).
It is LGPL-licensed material from the package, so the same notice obligations apply to it.

**Open items:**

1. **The complete solution inventory is not done (open G1-18 condition and production gate, above).** This section
   covers only the S4b-1 additions. The rest of the
   backend's packages (Microsoft, Npgsql, Serilog, StackExchange.Redis and others) and the frontend's npm packages have
   not been recorded here.
2. Hangfire.PostgreSql's package does not include the LGPL text it refers to. A distribution would have to supply it.
   This is relevant only for binary distribution, which needs the separate review anyway.
3. Hangfire.Core's `NOTICES` lists embedded third-party components. Their notices travel with the package. They have
   not been reviewed one by one.

## 1a. File storage (OB-61 part 4, recorded 2026-12-06): PARTIAL inventory, four packages only

The owner approved `AWSSDK.S3` 4.1.4 on 2026-12-06 for the R2 file store (`Infrastructure/Storage/R2FileStore.cs`).
Values come from the package `.nuspec` files in the local NuGet cache.

| Package | Version | How referenced | Licence (from the package) | Licence files in the package | Ships in |
|---|---|---|---|---|---|
| AWSSDK.S3 | 4.1.4 | Direct, `LearningPlatform.Infrastructure` | `Apache-2.0` (SPDX expression) | none | API, Worker (unused there) |
| AWSSDK.Core | 4.1.1.3 | Transitive, through AWSSDK.S3 | `Apache-2.0` (SPDX expression) | none | API, Worker |
| AWSSDK.Extensions.Numerics | 4.1.0 | Transitive, through AWSSDK.Core | `Apache-2.0` (SPDX expression) | none | API, Worker |
| System.IO.Hashing | 11.0.0 | Transitive, through AWSSDK.Core | `MIT` (SPDX expression) | `THIRD-PARTY-NOTICES.TXT` | API, Worker |

`dotnet list package --vulnerable --include-transitive` on 2026-12-06: none in any of the 8 projects. AWS SDK for
.NET v3 reached end of support on 2026-06-01 (AWS version support matrix), so v3 is not used.

## 2. Upstream maintenance review (owner decision, 2026-12-04)

The pinned versions are reviewed:

- **monthly**;
- **at once** on any of these triggers:
  - a security advisory for Hangfire.Core, Hangfire.NetCore, Hangfire.PostgreSql, Dapper, Newtonsoft.Json or Npgsql;
  - a fix released for Hangfire.PostgreSql issue #431, or new activity on issues #427 or #413;
  - a new release of any of the three Hangfire packages;
  - the repository being archived, or a change of maintainer;
  - a major .NET or Npgsql upgrade.

Each review records its date, the versions checked, any advisories found and the decision taken. A version change is a
code change and needs approval: Hangfire.PostgreSql 1.21.1 is **rejected**.

For Hangfire.PostgreSql it also needs a new reviewed installer, and the provenance test fails until one exists.

| Date | Reviewer | Versions checked | Advisories | Decision |
|---|---|---|---|---|
| 2026-12-04 | S4b-1 implementation | The five above | `dotnet list package --vulnerable --include-transitive`: none in any of the 8 projects | Baseline |
