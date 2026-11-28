# Phase 4 and 5 Repository Audit

Audit date: 2026-11-28. The checked-in repository is authoritative; this report records observed code and schema, not deployment state.

## Scope and current findings

The solution targets .NET 9, uses Clean Architecture projects, EF Core with Npgsql, PostgreSQL migrations, Hangfire, and xUnit. `dotnet build LoopGame.sln --no-restore` succeeds before the changes described in this audit, with 22 compiler warnings and no errors.

### Existing records and key types

| Record | Key and observed references | Location |
| --- | --- | --- |
| Player | `PlayerId: int`; current shift is `int?` | `LoopGame.Domain/Entities/Player/Player.cs` |
| Shift | `ShiftId: int` | `LoopGame.Domain/Entities/Narrative/Shift.cs` |
| PracticeTask | `TaskId: int`, `ShiftId: int`, one `ConceptTag`, mutable task fields | `LoopGame.Domain/Entities/Code/PracticeTask.cs` |
| TestCase | `TestCaseId: int`, nullable task or side-task FK | `LoopGame.Domain/Entities/Code/TestCase.cs` |
| PracticeAttempt | `AttemptId: int`, `PlayerId: int`, `TaskId: int`; `SessionId: Guid?`; erroneous/unmapped `ShiftId: Guid?` | `LoopGame.Domain/Entities/Code/PracticeAttempt.cs` |
| PlayerSession | `Id: Guid`, `PlayerId: int`, `ShiftId: int?` | `LoopGame.Domain/Entities/Assessment/PlayerSession.cs` |
| AssessmentEvent | `EventId: long`, `PlayerId: int`, optional session (`Guid`), shift (`int`), task (`int`) | `LoopGame.Domain/Entities/Assessment/AssessmentEvent.cs` |
| ConceptMasterySnapshot | `SnapshotId: int`, player and shift `int` | `LoopGame.Domain/Entities/Assessment/ConceptMasterySnapshot.cs` |
| TaskTransitionEvent | no declared primary key; player/session/task FKs; no configuration or DbSet found | `LoopGame.Domain/Entities/Assessment/TaskTransitionEvent.cs` |

`PlayerId` being `int` is consistent across the Player aggregate and Identity user key; session identity is independently a `Guid`. `ShiftId` is consistently `int` in `Shift`, session, event, task, progression, and snapshot. `PracticeAttempt.ShiftId: Guid?` is the outlier, has no configured FK, and should be removed or corrected to `int?` only if a meaningful persisted association is required. The attempt already identifies its task, from which shift can be derived, so duplicating that FK is unnecessary.

### Current relationship diagram

```mermaid
erDiagram
    PLAYER ||--o{ PLAYER_SESSION : owns
    SHIFT o|--o{ PLAYER_SESSION : context
    PLAYER ||--o{ ASSESSMENT_EVENT : owns
    PLAYER_SESSION o|--o{ ASSESSMENT_EVENT : session_id_present_but_no_fk
    SHIFT o|--o{ ASSESSMENT_EVENT : context
    PRACTICE_TASK o|--o{ ASSESSMENT_EVENT : context
    SHIFT ||--o{ PRACTICE_TASK : contains
    PLAYER ||--o{ PRACTICE_ATTEMPT : submits
    PRACTICE_TASK ||--o{ PRACTICE_ATTEMPT : receives
    PRACTICE_TASK ||--o{ TEST_CASE : evaluates
    PLAYER ||--o{ MASTERY_SNAPSHOT : owns
    SHIFT ||--o{ MASTERY_SNAPSHOT : scopes
    PLAYER_SESSION ||--o{ TASK_TRANSITION_EVENT : intended_but_unconfigured
```

### Audit findings

1. **Session/event flow:** `SessionService` supports start, heartbeat, pause, resume, end, and time calculation. It lacks lifecycle validation (repeat pause/end, heartbeat while paused, inactivity close), currently calculates elapsed time from session start without pause/heartbeat boundaries, and is not registered in `LoopGame.Application/DependencyInjection.cs` nor exposed by a controller.
2. **Broken context propagation:** `AssessmentEventDto` has session, shift, and task fields, but `GameEventDto` omits shift and task and its conversion drops context. `PracticeService` does not fetch current session context. `AssessmentEvent.SessionId` has no FK/navigation; therefore invalid or cross-player session IDs may be stored.
3. **Attempt audit:** attempt sequence is not uniquely constrained; `PracticeAttemptService` does not populate session context, task shift, correctness, or first-attempt correctness. `SubmittedCode` is persisted in plaintext. `PracticeService` saves the attempt once before progression/reward, then later saves the rest, so a failure can leave a durable attempt without its corresponding progression transaction.
4. **Mastery scope:** `AssessmentService.ComputeMasteryAsync(playerId, shiftId)` reads all player events, groups globally by concept, and writes those values into the requested shift's snapshot. This is not shift isolation. Re-running is mostly upsert-safe, but stale concepts are not removed and uniqueness is not visible in the reviewed configuration.
5. **Task history:** admin updates mutate `PracticeTask` and `TestCase` in place. Attempts refer only to the mutable task, so task content and expected behavior at attempt time cannot be reconstructed.
6. **Taxonomy:** `Concept` is a curriculum enum (`Basics`, `Variables`, `Conditions`, `Loops`, `Functions`, `Arrays`, `Pointers`, `Strings`, `Structs`, `Unions`, `Enums`, `FileIO`); technical errors are not represented as structured classifications. CodeRunner exposes statuses but the application `TestCaseResult` drops status/error/exit code, making compilation/runtime/timeout/infrastructure distinctions unavailable to callers.
7. **Reliability:** gameplay publishes events after saving through in-process `IEventPublisher`; `AssessmentEventHandler` enqueues Hangfire work and catches/logs enqueue errors without recovery. There is no outbox entity, atomic event write, idempotency key, retry/dead-letter state, or dispatcher recovery. Narrative choice already has `PlayerChoice`, `ConsequenceQueue`, and Hangfire jobs; no general outbox entity was found.
8. **EF/schema:** configurations exist for PlayerSession, AssessmentEvent, PracticeAttempt, and PracticeTask and are assembly-discovered by `AppDbContext`. Recent migration `20261128081259_AddSessionAndTaskContextToAssessmentEvents` adds shift/task FKs but not session FK. `TaskTransitionEvent` lacks a key/configuration/DbSet/migration and is currently inert. Migrations exist through that latest migration; actual database application state cannot be inferred from source.
9. **Delete/history semantics:** player-owned session/event/attempt rows cascade on player deletion; task attempts restrict task deletion; assessment task/shift context is SetNull. Current soft-delete (`Player.DeletedAt`) reduces immediate player history loss, but hard-delete cascades can erase telemetry. No immutable task version exists.
10. **Study context:** no Study, enrollment, participant assignment, or instrument entities were found. The supplied gap analysis correctly scopes this as absent; no research identifiers should be invented for this phase without a protocol.
11. **Isolation/authorization:** session methods scope lookups by both session and player for mutations, but `CalculateActiveTimeAsync(Guid)` has no owner check. No session controller was found. Authorization for other endpoints needs separate endpoint review; this phase must not treat client-supplied IDs as trusted ownership.

### Target telemetry and history model

The target is an additive model using existing key conventions: `PlayerId` and `ShiftId` remain `int`; `PlayerSession.Id` remains `Guid`; task versions use integer surrogate keys and task-local version numbers. Keep `PracticeTask` as the mutable authoring/current pointer and create immutable version snapshots; attempts reference the exact version. Taxonomy is versioned in application definitions for this compact, controlled curriculum, and each attempt stores the version and deterministic classification output; no unsupported concepts are added. Research study/instrument entities stay out of scope absent an approved study protocol.

```mermaid
erDiagram
    PLAYER ||--o{ PLAYER_SESSION : owns
    SHIFT o|--o{ PLAYER_SESSION : context
    PLAYER_SESSION ||--o{ ASSESSMENT_EVENT : groups
    PLAYER ||--o{ ASSESSMENT_EVENT : owns
    SHIFT o|--o{ ASSESSMENT_EVENT : context
    PRACTICE_TASK o|--o{ ASSESSMENT_EVENT : context
    SHIFT ||--o{ PRACTICE_TASK : contains
    PRACTICE_TASK ||--|{ PRACTICE_TASK_VERSION : versions
    PRACTICE_TASK_VERSION ||--o{ PRACTICE_TEST_CASE_VERSION : freezes
    PLAYER ||--o{ PRACTICE_ATTEMPT : submits
    PLAYER_SESSION o|--o{ PRACTICE_ATTEMPT : context
    PRACTICE_TASK_VERSION ||--o{ PRACTICE_ATTEMPT : exact_version
    PLAYER ||--o{ MASTERY_SNAPSHOT : owns
    SHIFT ||--o{ MASTERY_SNAPSHOT : scopes
    PLAYER_SESSION ||--o{ TASK_TRANSITION_EVENT : configured_if_activated
    CHOICE ||--o| NARRATIVE_OUTBOX_MESSAGE : schedules
```

In the target, the outbox message has a stable event ID/idempotency key, serialized event payload, state, attempt count, next-attempt time, and diagnostic error metadata. The business row and outbox row must share one database transaction. Successfully dispatched messages are retained or pruned only under an explicit retention policy; failures remain queryable. Session references use restrictive or set-null semantics based on retention needs, with ownership validated in application logic.

## Change sequencing

Implement only after this audit: first repair context/type consistency and establish constraints; then add taxonomy/task version persistence; then reliable outbox dispatch and tests. A migration may append corrections but must not rewrite earlier migration history. PostgreSQL integration coverage requires a configured PostgreSQL test connection; the current test project references EF InMemory only, so provider-specific claims require actual PostgreSQL availability.

## Implemented changes

### Domain and persistence

- `PracticeTaskVersion` is an immutable, task-owned snapshot containing title, instructions, starter code, concept, difficulty, attempt limit, reward, and a JSON snapshot of test inputs/expected outputs/visibility. Attempts now point to that exact version. Existing task/attempt rows are backfilled as version 1 by `20261128101733_Phase4TaskVersionTaxonomyAndOutbox`; prior migration files remain unchanged.
- `PracticeAttempt` now records a per-player/task attempt sequence, first-attempt correctness, test-derived correctness, taxonomy version 1, technical error, learning category, classification source/confidence/confirmation/explanation/time, optional session, and optional idempotency key. A database unique index protects sequence and request keys.
- Technical classification uses CodeRunner's execution status. `LearningCategory` remains `Unknown` unless reliable concept-specific evidence exists; no category is inferred from the task's concept or error count. The taxonomy is application-versioned because the repository has a compact, code-owned curriculum enum and no taxonomy administration workflow. Historical attempts retain their version and result.
- `PlayerSession` persists pause time and accumulated active seconds; session APIs derive player identity from the authenticated claim. Heartbeats reject foreign, paused, ended, or expired sessions. Session IDs remain `Guid`; `PlayerId` and `ShiftId` remain `int`.
- `AssessmentEvent` and `PracticeAttempt` have optional composite `(SessionId, PlayerId)` FKs to `PlayerSession (Id, PlayerId)`, preventing cross-player session assignment. `AssessmentEvent` also retains the current optional Shift and Task FKs. `TaskTransitionEvent` now has an identity primary key and explicit FK/index/delete configuration.
- `AssessmentOutboxMessage` and `NarrativeOutboxMessage` are durable dispatch records. The latter has a unique `ChoiceId`, so one player choice creates at most one deferred-consequence request. Hangfire dispatch is retried with exponential delay up to ten enqueue attempts, then retained as `DeadLetter`. The narrative generation job already has Hangfire retry and an idempotent runtime beat key; generated beat/consequence/queue writes remain transactional.
- `ConceptMasterySnapshot` now has a unique `(PlayerId, ShiftId, ConceptTag)` index; migration `20261128102546_AddMasterySnapshotUniqueness` retains the newest row if a database already contains duplicate snapshots for the same scope.

### Event, task, and mastery flow

Practice task admin writes create a new version when task content or its test cases change. Code execution, reward, classification, and attempt history use the loaded immutable version. Practice events carry ShiftId and TaskId through `GameEventDto` and `AssessmentEventDto`; evaluated narrative choices carry ShiftId; hints attach the player's current shift. SessionId is accepted on code submission and validated against player ownership, active status, and shift before persistence.

The complete code submission (attempt, progression, reward ledger, and telemetry outbox rows) now runs inside one unit-of-work transaction; execution happens before opening the transaction. Evaluated choices and their telemetry plus deferred narrative outbox row are saved with the choice; the hint counter and telemetry outbox row are also saved together. Assessment events are dispatched through `AssessmentOutboxDispatcher`; deferred narrative work uses `NarrativeOutboxDispatcher`. The recurring Hangfire jobs poll once per minute. Assessment records are deduplicated by the stable outbox `EventKey`; practice request replay is deduplicated when the caller supplies `IdempotencyKey`.

Mastery now uses only events explicitly attributed to the requested shift and excludes progression-only records and records with no weighted evidence. Previously unscoped history remains unscoped instead of being guessed into a shift. AI-generated beats remain excluded from evaluable choice events by the existing `ChoiceService` rule.

### Relationship and delete rules added

| Relationship | Cardinality / FK | Delete behavior and reason |
| --- | --- | --- |
| Player → PlayerSession | one-to-many, `PlayerId:int` | Cascade under existing player-owned runtime retention; soft deletion remains normal lifecycle. |
| Shift → PlayerSession | one-to-many optional, `ShiftId:int?` | SetNull to preserve a session if its curriculum shift is removed. |
| PlayerSession → AssessmentEvent / PracticeAttempt | optional one-to-many composite session/player FK | Restrict; preserve session boundaries while telemetry/attempts refer to them and enforce same-player ownership. |
| PracticeTask → PracticeTaskVersion | one-to-many | Restrict; versions cannot outlive/delete their authoring task implicitly. |
| PracticeTaskVersion → PracticeAttempt | one-to-many | Restrict; historical task meaning cannot be deleted while attempts depend on it. |
| Player → TaskTransitionEvent | one-to-many | Cascade for player-owned transition events. |
| PlayerSession → TaskTransitionEvent | one-to-many composite session/player FK | Cascade; transitions are session-owned. |
| Task → TaskTransitionEvent.FromTask | optional many-to-one | SetNull to preserve transition history if an old task reference is removed. |
| Task → TaskTransitionEvent.ToTask | many-to-one | Restrict because destination task is required to interpret the transition. |
| Choice → NarrativeOutboxMessage | one-to-zero/one enforced by unique ChoiceId | Restrict; dispatch intent must not silently disappear while its triggering choice exists. |
| Player/Shift/Concept → ConceptMasterySnapshot | unique scoped snapshot | Existing Player cascade and Shift restrict retained; duplicate scope prevented. |

### Migrations and verification

- `20261128101733_Phase4TaskVersionTaxonomyAndOutbox`: creates session and transition tables that were absent from earlier migration history, adds task versions, attempt classification/context fields and assessment outbox; backfills version 1, attempt order, and correctness from existing test-result JSON before adding FK/unique constraints.
- `20261128102413_AddClassificationProvenance`: records source, confidence, confirmation, explanation, and classification time.
- `20261128102546_AddMasterySnapshotUniqueness`: deduplicates snapshot scopes deterministically and adds the composite unique index.
- `20261128103044_AddPracticeSubmissionIdempotency`: adds nullable client request key and a unique filtered index.
- `20261128103313_AddNarrativeOutbox`: adds durable narrative job intent keyed uniquely by choice.
- `20261128104023_AddErrorTaxonomyConstraints`: constrains persisted technical error, learning category, source, and confidence values to the active versioned taxonomy.
- `dotnet ef migrations has-pending-model-changes` reports no pending model changes. An idempotent SQL migration script was generated successfully. The script and SQL were not applied to a live PostgreSQL instance because no test connection string or Docker executable is available in this environment.
- Targeted unit tests for assessment, classification, session lifecycle, event publishing/outbox retry, narrative, choice, and hints pass. Full offline suite passes after tagging real Docker tests as Integration: 191 passed. The first `Category=Integration` run had 7 existing Supabase database tests pass and 3 Docker sandbox tests fail because Docker is unavailable. Those Supabase tests do not exercise the new Phase 4/5 schema. During that run, the old Supabase fixture selected an existing player and deleted that player's economy, inventory, subscription, and transaction rows during cleanup. This was an unintended destructive side effect. The implicit connection fallback has been removed, and the fixture now creates and cleans only a uniquely named test user/player/item; future runs require an explicitly configured isolated `LOOPGAME_TEST_POSTGRES` database. No further database access was made after discovering the side effect. Data recovery requires a database backup or point-in-time restore and cannot be performed from this code change.

### Remaining limits

- No Study, enrollment, condition, standardized instrument, or research outcome tables were added because the repository contains no approved study protocol or identifiers. Research assessments remain separate work.
- No AI misconception classifier is enabled. Technical classification is deterministic; learning category remains Unknown pending sufficient evidence.
- `TimeSpentSec` remains client supplied gameplay metadata; server-side session active seconds are the authoritative session measure. Attempts can be linked to sessions when clients send SessionId; legacy clients may omit it.
- Outbox enqueue is at-least-once. Event and narrative generation consumers are idempotent, but the dispatcher does not provide exactly-once execution. Dead-letter recovery requires operational inspection/requeue.
- The new PostgreSQL migrations have not been applied to a database, and no live integration tests cover the new session, task-version, classification, snapshot, or outbox schema. The current environment has neither `LOOPGAME_TEST_POSTGRES` nor Docker.
- Outbox measures cover assessment telemetry and deferred narrative consequences. Other Hangfire flows, such as side-task generation, retain their preexisting dispatch behavior.
