-- =====================================================================================================================
-- LearningPlatform: database inventory for backup verification (G3)
-- =====================================================================================================================
--
-- Read-only. Prints one line per fact, each starting with "LPINV<TAB>kind<TAB>name<TAB>": the migration history, the
-- schema objects (definitions as SHA-256 digests) and, per table, the row count and the SHA-256 of its rows. It never
-- prints row contents. Its output is still confidential operational metadata (object names, row counts, sequence
-- values, content digests): keep it with the backups, never publish it.
--
-- Used twice: by backup-with-manifest.sh inside the same exported snapshot as pg_dump (the manifest), and by
-- verify-backup.sh against the disposable restore. Both runs compare these lines. Ownership and privileges are not
-- inventoried: the verification restores with --no-owner --no-privileges (roles are cluster-wide, not in the dump).
--
-- Session settings fix every text rendering a digest depends on, so the same data always gives the same digest.
-- =====================================================================================================================

\set ON_ERROR_STOP 1
\pset format unaligned
\pset tuples_only on
\pset footer off
SET client_min_messages = warning;
SET TimeZone = 'UTC';
SET DateStyle = 'ISO, YMD';
SET IntervalStyle = 'postgres';
SET extra_float_digits = 3;
SET bytea_output = 'hex';

-- The application schemas: everything except the system ones.
\set lp_schemas 'n.nspname NOT IN (''pg_catalog'', ''information_schema'', ''pg_toast'') AND n.nspname NOT LIKE ''pg\\_temp\\_%'' AND n.nspname NOT LIKE ''pg\\_toast\\_temp\\_%'''

SELECT concat_ws(E'\t', 'LPINV', 'meta', 'server_major', (current_setting('server_version_num')::int / 10000)::text);

-- Migration history (EF Core), when the table exists.
SELECT format($q$SELECT concat_ws(E'\t', 'LPINV', 'migration', migration_id, product_version)
                  FROM public.__ef_migrations_history ORDER BY migration_id COLLATE "C"$q$)
 WHERE pg_catalog.to_regclass('public.__ef_migrations_history') IS NOT NULL
\gexec

SELECT concat_ws(E'\t', 'LPINV', 'schema', n.nspname)
  FROM pg_catalog.pg_namespace n WHERE :lp_schemas ORDER BY 1;

SELECT concat_ws(E'\t', 'LPINV', 'extension', e.extname, e.extversion)
  FROM pg_catalog.pg_extension e ORDER BY 1;

SELECT concat_ws(E'\t', 'LPINV', 'relation', n.nspname || '.' || c.relname, c.relkind::text)
  FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
 WHERE :lp_schemas AND c.relkind IN ('r', 'p', 'v', 'm', 'S', 'f')
 ORDER BY 1;

SELECT concat_ws(E'\t', 'LPINV', 'column', n.nspname || '.' || c.relname || '.' || a.attname,
                 a.attnum::text, pg_catalog.format_type(a.atttypid, a.atttypmod), a.attnotnull::text,
                 a.attidentity::text, a.attgenerated::text,
                 encode(sha256(convert_to(coalesce(pg_catalog.pg_get_expr(d.adbin, d.adrelid), ''), 'UTF8')), 'hex'))
  FROM pg_catalog.pg_attribute a
  JOIN pg_catalog.pg_class c ON c.oid = a.attrelid
  JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
  LEFT JOIN pg_catalog.pg_attrdef d ON d.adrelid = a.attrelid AND d.adnum = a.attnum
 WHERE :lp_schemas AND c.relkind IN ('r', 'p', 'v', 'm', 'f') AND a.attnum > 0 AND NOT a.attisdropped
 ORDER BY 1;

-- Constraints, indexes and triggers: the SHA-256 of the definition exactly as PostgreSQL renders it, with ONE exception.
-- A CHECK expression, partial-index predicate or trigger WHEN condition comparing a varchar column with an IN list is
-- stored by the source as
--     (ARRAY['a'::character varying, 'b'::character varying])::text[]
-- and, after pg_dump re-parses that text on restore, as the equivalent
--     ARRAY[('a'::character varying)::text, ('b'::character varying)::text]
-- (an array cast applied element by element; a second restore keeps that form). For CHECK constraints, partial
-- indexes and triggers with a WHEN condition only, the first form is rewritten into the second before hashing. Nothing else is changed: grouping,
-- whitespace, operators, literals and every other cast are compared byte for byte, so any other difference fails.
-- The rewrite applies only to arrays of plain string literals with simple type names (pattern "arr"; "elem" is one
-- literal with its cast). Verified on 2026-12-10 against every definition of the migrated schema: the CHECK
-- constraints and partial indexes that change on restore change exactly this way, and nothing else changes. Triggers
-- were added on 2026-12-19: L3.1's content.versions.trg_versions_video_ready (WHEN ... NEW.state IN ('Submitted',
-- 'Published')) re-renders on restore exactly this way (reproduced), which no earlier trigger condition did.
WITH re(arr, elem) AS (
  VALUES ($re$\(ARRAY\[('(?:[^']|'')*'::[a-z][a-z ]*[a-z](?:, '(?:[^']|'')*'::[a-z][a-z ]*[a-z])*)\]\)::([a-z][a-z ]*[a-z])\[\]$re$,
          $re$('(?:[^']|'')*'::[a-z][a-z ]*[a-z])$re$)
), defs(head, def, rewrite) AS (
  SELECT concat_ws(E'\t', 'LPINV', 'constraint', n.nspname || '.' || c.relname || '.' || k.conname, k.contype::text,
                   k.convalidated::text),
         pg_catalog.pg_get_constraintdef(k.oid), k.contype = 'c'
    FROM pg_catalog.pg_constraint k
    JOIN pg_catalog.pg_class c ON c.oid = k.conrelid
    JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
   WHERE :lp_schemas
  UNION ALL
  SELECT concat_ws(E'\t', 'LPINV', 'index', n.nspname || '.' || i.relname),
         pg_catalog.pg_get_indexdef(i.oid), x.indpred IS NOT NULL
    FROM pg_catalog.pg_index x
    JOIN pg_catalog.pg_class i ON i.oid = x.indexrelid
    JOIN pg_catalog.pg_namespace n ON n.oid = i.relnamespace
   WHERE :lp_schemas
  UNION ALL
  SELECT concat_ws(E'\t', 'LPINV', 'trigger', n.nspname || '.' || c.relname || '.' || t.tgname, t.tgenabled::text),
         pg_catalog.pg_get_triggerdef(t.oid), t.tgqual IS NOT NULL
    FROM pg_catalog.pg_trigger t
    JOIN pg_catalog.pg_class c ON c.oid = t.tgrelid
    JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
   WHERE :lp_schemas AND NOT t.tgisinternal
)
SELECT d.head || E'\t' || encode(sha256(convert_to(CASE WHEN d.rewrite THEN r.def ELSE d.def END, 'UTF8')), 'hex')
  FROM defs d
 CROSS JOIN re
 CROSS JOIN LATERAL (
       -- The text between matches, each followed by its rewritten match (piece i is followed by match i).
       SELECT string_agg(p.piece || coalesce('ARRAY[' || pg_catalog.regexp_replace(m.g[1], re.elem, '(\1)::' || m.g[2], 'g') || ']', ''),
                         '' ORDER BY p.i) AS def
         FROM pg_catalog.regexp_split_to_table(d.def, re.arr) WITH ORDINALITY AS p(piece, i)
         LEFT JOIN pg_catalog.regexp_matches(d.def, re.arr, 'g') WITH ORDINALITY AS m(g, i) ON m.i = p.i) r
 ORDER BY 1;

SELECT concat_ws(E'\t', 'LPINV', 'function', n.nspname || '.' || p.proname || '(' || pg_catalog.pg_get_function_identity_arguments(p.oid) || ')',
                 p.prosecdef::text, coalesce(array_to_string(p.proconfig, ','), ''),
                 encode(sha256(convert_to(pg_catalog.pg_get_functiondef(p.oid), 'UTF8')), 'hex'))
  FROM pg_catalog.pg_proc p JOIN pg_catalog.pg_namespace n ON n.oid = p.pronamespace
 WHERE :lp_schemas AND p.prokind IN ('f', 'p')
   AND NOT EXISTS (SELECT 1 FROM pg_catalog.pg_depend dep WHERE dep.objid = p.oid AND dep.deptype = 'e')
 ORDER BY 1;

SELECT concat_ws(E'\t', 'LPINV', 'view', n.nspname || '.' || c.relname,
                 encode(sha256(convert_to(pg_catalog.pg_get_viewdef(c.oid), 'UTF8')), 'hex'))
  FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
 WHERE :lp_schemas AND c.relkind IN ('v', 'm')
 ORDER BY 1;

SELECT concat_ws(E'\t', 'LPINV', 'enum', n.nspname || '.' || t.typname,
                 string_agg(e.enumlabel, ',' ORDER BY e.enumsortorder))
  FROM pg_catalog.pg_type t
  JOIN pg_catalog.pg_namespace n ON n.oid = t.typnamespace
  JOIN pg_catalog.pg_enum e ON e.enumtypid = t.oid
 WHERE :lp_schemas
 GROUP BY n.nspname, t.typname
 ORDER BY 1;

SELECT concat_ws(E'\t', 'LPINV', 'sequence', s.schemaname || '.' || s.sequencename, coalesce(s.last_value::text, 'unset'))
  FROM pg_catalog.pg_sequences s JOIN pg_catalog.pg_namespace n ON n.nspname = s.schemaname
 WHERE :lp_schemas
 ORDER BY 1;

SELECT concat_ws(E'\t', 'LPINV', 'large_objects', 'count', count(*)::text) FROM pg_catalog.pg_largeobject_metadata;

-- Per table: the row count and the SHA-256 of its rows in a fixed order (row text, collation "C").
-- Limit: each table's rows are aggregated into one text value, so a table whose text form exceeds about 1 GB (the
-- PostgreSQL text limit) makes this query, and therefore the backup, fail. It fails closed; replace it with a
-- streaming digest before any table can grow that large.
SELECT format($q$SELECT concat_ws(E'\t', 'LPINV', 'rows', %L, count(*)::text,
                     encode(sha256(convert_to(coalesce(string_agg(t::text, E'\n' ORDER BY t::text COLLATE "C"), ''), 'UTF8')), 'hex'))
                FROM ONLY %I.%I t$q$, n.nspname || '.' || c.relname, n.nspname, c.relname)
  FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
 WHERE :lp_schemas AND c.relkind = 'r'
 ORDER BY n.nspname COLLATE "C", c.relname COLLATE "C"
\gexec
