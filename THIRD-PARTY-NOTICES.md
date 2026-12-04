# Third-party notices

LearningPlatform uses third-party software. This file lists the notices for the background-job dependencies added in
G1 S4b-1 (2026-12-04). It does **not** yet cover every dependency of the solution: that inventory is open work, recorded
in [docs/architecture/dependency-licences.md](docs/architecture/dependency-licences.md).

The licence for each component below is the one stated in that package's own metadata and licence files, not an
assumption. The components are used **unmodified**, as published on NuGet. The full licence texts ship inside each
package (for example `COPYING` and `COPYING.LESSER` in the Hangfire packages). They must be kept with every copy of the
software that is distributed.

**Hosted SaaS only.** These components are approved for the hosted SaaS model. Distributing binaries (self-hosted or
on-premises) needs a separate licence-compliance review first (owner decision, 2026-12-04).

| Component | Version | Licence | Copyright | Source |
|---|---|---|---|---|
| Hangfire.Core | 1.8.25 | LGPL-3.0-or-later; a commercial licence is also offered (not used) | © 2013-2026 Hangfire OÜ | https://github.com/HangfireIO/Hangfire |
| Hangfire.NetCore | 1.8.25 | LGPL-3.0-or-later; a commercial licence is also offered (not used) | © 2019-2026 Hangfire OÜ | https://github.com/HangfireIO/Hangfire |
| Hangfire.PostgreSql | 1.20.13 | LGPL-3.0 (package `LICENSE.md`; see the note below) | © 2014-2024 Frank Hommers and others | https://github.com/frankhommers/Hangfire.PostgreSql |
| Dapper | 2.0.123 (transitive, through Hangfire.PostgreSql) | Apache-2.0 | © 2019 Stack Exchange, Inc. | https://github.com/DapperLib/Dapper |
| Newtonsoft.Json | 13.0.4 | MIT | © James Newton-King 2008 | https://github.com/JamesNK/Newtonsoft.Json |

**Note on Hangfire.PostgreSql's licence.** Its `LICENSE.md` says "licensed under the terms of the LGPLv3 license" and
links to the LGPL-3.0 text. It does not say whether a later version may be chosen, so this record treats it as
LGPL-3.0 exactly.

**Notices of components inside Hangfire.Core.** Hangfire.Core 1.8.25 ships a `NOTICES` file listing the third-party
software it includes or derives from, among them LibLog (MIT) and NCrontab (Apache-2.0). That file is part of the
package and is kept with it. It has not been copied here, to avoid an unreviewed second copy.

**Where the assemblies ship (Option A, owner-approved).** All five assemblies are in the Worker's output **and** in the
API's publish output. The API references Infrastructure, so it carries them, but it never uses them: it registers no
Hangfire service (tested). These notices therefore apply to both. (Database-level isolation of the API from the
`hangfire` schema is a separate, still-open deployment requirement; see `database/scripts/hangfire/README.md`.)
