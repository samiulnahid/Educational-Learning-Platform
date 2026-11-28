-- C.1b measurement dataset for Student academic browsing. DISPOSABLE DATABASES ONLY: never run it against a real,
-- shared or development database. Deterministic: every id is derived from its position (md5 → uuid), so every run
-- gets the same tree.
--
-- Classes 6, 7, 8 and 9 × 10 subjects × 20 chapters × 10 topics × 10 subtopics, all Published in the initial
-- edition. Every item has a Bangla name; nine in ten also have an English name (the tenth shows the fallback).
-- Totals: 40 subjects, 800 chapters, 8,000 topics, 80,000 subtopics.

BEGIN;

CREATE TEMP TABLE perf_edition AS SELECT id FROM academic.curriculum_editions ORDER BY created_at LIMIT 1;

INSERT INTO academic.subjects (id, edition_id, class_id, code, display_order, created_at, status, published_at, first_published_at)
SELECT md5('perf-s-' || g || '-' || s)::uuid, (SELECT id FROM perf_edition), c.id, 'PERF' || s, s, now(), 'Published', now(), now()
FROM academic.classes c, generate_series(1, 10) s, LATERAL (SELECT c.grade AS g) x
WHERE c.grade IN (6, 7, 8, 9);

INSERT INTO academic.chapters (id, subject_id, display_order, created_at, status, published_at, first_published_at)
SELECT md5('perf-c-' || s.id || '-' || n)::uuid, s.id, n, now(), 'Published', now(), now()
FROM academic.subjects s, generate_series(1, 20) n
WHERE s.code LIKE 'PERF%';

INSERT INTO academic.topics (id, chapter_id, display_order, created_at, status, published_at, first_published_at)
SELECT md5('perf-t-' || ch.id || '-' || n)::uuid, ch.id, n, now(), 'Published', now(), now()
FROM academic.chapters ch JOIN academic.subjects s ON s.id = ch.subject_id, generate_series(1, 10) n
WHERE s.code LIKE 'PERF%';

INSERT INTO academic.subtopics (id, topic_id, display_order, created_at, status, published_at, first_published_at)
SELECT md5('perf-u-' || t.id || '-' || n)::uuid, t.id, n, now(), 'Published', now(), now()
FROM academic.topics t
JOIN academic.chapters ch ON ch.id = t.chapter_id
JOIN academic.subjects s ON s.id = ch.subject_id, generate_series(1, 10) n
WHERE s.code LIKE 'PERF%';

-- Translations: Bangla for every item, English for nine in ten (display_order not divisible by 10).
INSERT INTO academic.subject_translations (subject_id, language_code, name, created_at)
SELECT id, 'bn', 'বিষয় ' || display_order, now() FROM academic.subjects WHERE code LIKE 'PERF%'
UNION ALL
SELECT id, 'en', 'Subject ' || display_order, now() FROM academic.subjects WHERE code LIKE 'PERF%' AND display_order % 10 <> 0;

INSERT INTO academic.chapter_translations (chapter_id, language_code, name, created_at)
SELECT ch.id, 'bn', 'অধ্যায় ' || ch.display_order, now()
FROM academic.chapters ch JOIN academic.subjects s ON s.id = ch.subject_id WHERE s.code LIKE 'PERF%'
UNION ALL
SELECT ch.id, 'en', 'Chapter ' || ch.display_order, now()
FROM academic.chapters ch JOIN academic.subjects s ON s.id = ch.subject_id WHERE s.code LIKE 'PERF%' AND ch.display_order % 10 <> 0;

INSERT INTO academic.topic_translations (topic_id, language_code, name, created_at)
SELECT t.id, 'bn', 'বিষয়বস্তু ' || t.display_order, now()
FROM academic.topics t JOIN academic.chapters ch ON ch.id = t.chapter_id JOIN academic.subjects s ON s.id = ch.subject_id
WHERE s.code LIKE 'PERF%'
UNION ALL
SELECT t.id, 'en', 'Topic ' || t.display_order, now()
FROM academic.topics t JOIN academic.chapters ch ON ch.id = t.chapter_id JOIN academic.subjects s ON s.id = ch.subject_id
WHERE s.code LIKE 'PERF%' AND t.display_order % 10 <> 0;

INSERT INTO academic.subtopic_translations (subtopic_id, language_code, name, created_at)
SELECT u.id, 'bn', 'উপবিষয় ' || u.display_order, now()
FROM academic.subtopics u JOIN academic.topics t ON t.id = u.topic_id JOIN academic.chapters ch ON ch.id = t.chapter_id
JOIN academic.subjects s ON s.id = ch.subject_id WHERE s.code LIKE 'PERF%'
UNION ALL
SELECT u.id, 'en', 'Subtopic ' || u.display_order, now()
FROM academic.subtopics u JOIN academic.topics t ON t.id = u.topic_id JOIN academic.chapters ch ON ch.id = t.chapter_id
JOIN academic.subjects s ON s.id = ch.subject_id WHERE s.code LIKE 'PERF%' AND u.display_order % 10 <> 0;

COMMIT;

ANALYZE;
