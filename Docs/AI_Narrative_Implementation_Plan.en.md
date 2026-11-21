# AI Narrative Implementation Plan for LoopGame

## Goal and Scope

Translate the architectural reference `LoopGame_Runtime_AI_Architecture_DotNet.md` into an actionable plan based on the repository's current state. This plan covers the .NET backend changes required to generate narrative during gameplay while preserving the manually authored educational content, assessment, and progression gates. It consists of three ordered tasks. Contract design can proceed in parallel with database groundwork, but full integration depends on completing Tasks 1 and 2.

## Current State

- The solution is divided into Domain / Application / Infrastructure / API layers and already contains the narrative entities `StoryBeat`, `Choice`, `Consequence`, and `ConsequenceQueue`, along with shift-start and choice-submission flows.
- `StoryBeat` currently has no `PlayerId`, `IsAiGenerated`, or generation-log reference. Beats are shared, and the ordering constraint requires `SequenceOrder` for narrative beats and `NULL` for consequence beats.
- `NarrativeService.GetNarrativeBeats` queries only by shift and type. `ChoiceService.GetChoices` and `SubmitChoice` check the shift, but do not establish beat ownership by player. `SubmitChoice` also does not handle missing player or choice before dereferencing the entities.
- `AiGenerationLog` and the existing `IAiSideTaskClient` are for generating side-task fields only. The log is associated with `PlayerId` and `TemplateId`; it should not be reused as a narrative log without an explicit extension or separation of concerns.
- Hangfire with PostgreSQL storage and workers is already enabled and used for assessment and side-task generation; there is no need to add another broker.
- `PlayerShiftProgress` does not currently store `SessionContext` or a narrative summary. The narrative AI service, its contract, and its validator do not exist.
- The attached reference is a design document, not operational instructions. This plan adopts its scope and constraints while adapting the execution order and details to the repository as it exists.

## Invariants for Implementation

1. Shifts, curriculum concepts, programming tasks, test cases, and progression gates remain human-authored and deterministic; AI does not generate them.
2. Every AI-generated choice in the MVP has `IsEvaluateable = false` and does not change `GateAttempts` or `ConceptMasterySnapshot`.
3. .NET alone decides player context, content validity, persistence, and fallback behavior; the Python service is stateless and has no database connection.
4. Deferred consequence generation runs through Hangfire; immediate branching at an anchor uses a synchronous request with a strict timeout, with a static fallback if the service fails.
5. Beats and choices owned by one player must not be accessible to another player through reading, saving, or submission.

---

## Task 1 — Establish Content Ownership and Context in the Domain and Database

**Objective:** Support storing AI-generated beats per player while keeping manually authored beats global, and close current access paths to content owned by another player.

### Required Changes

- **Domain — `StoryBeat`:** Add `int? PlayerId`, `bool IsAiGenerated` (default `false`), and the required player and generation-log references. Add `GenerationLogId` only after deciding the narrative-log design in this task; do not assume the existing side-task log is a general-purpose log.
- **Persistence — `StoryBeatConfiguration` and `AppDbContext`:** Define the player relationship, an appropriate delete policy (recommendation: cascade on player deletion, after reviewing the impact on existing `PlayerSave` / `PlayerChoice` relationships), a composite index on `(ShiftId, PlayerId)`, and a check constraint that disallows `IsAiGenerated=true` when `PlayerId=NULL`. Preserve the existing `CHK_Beat_SequenceOrder` constraint.
- **Generation log:** Choose one of two designs before the migration: extend `AiGenerationLog` to be polymorphic with an operation type and narrative-specific fields, or create a dedicated log such as `NarrativeGenerationLog`. In either case, store the operation/trigger, model, response time, validation/repair result, failure or fallback reason, and a link to the beat when available. Avoid storing personal data or sensitive prompts without need, and define a retention policy.
- **Player context:** Add `SessionContext` to `PlayerShiftProgress` only after defining its update lifecycle and size limit. A proposed maximum is 2 sentences / 120 tokens, as in the reference. Add a migration with a safe default for existing rows.
- **Migration:** Create a clearly named migration, update `AppDbContextModelSnapshot`, and check existing data before enforcing any new constraint. Verify foreign keys, indexes, and constraints in migrations; EF configuration alone does not prove that they exist in PostgreSQL.
- **Application — query isolation:** Update `NarrativeService` so shift display combines global beats (`PlayerId == null`) with beats belonging to the current player only (`PlayerId == playerId`), and applies the same policy when saving a beat or resuming the narrative.
- Update `ChoiceService.GetChoices`, `SubmitChoice`, and all related read/update paths so each verifies that the beat is global or owned by the player, belongs to the current shift, and that the player and choice exist before dereferencing them. A `BeatId` by itself must not grant access.
- Define how `PlayerChoice` records for private beats identify ownership, and permit such a record only after ownership has been verified. Review administrative/CRUD endpoints to ensure they cannot bypass player scoping when editing dynamic beats.

### Deliverables and Acceptance Criteria

- A migration that can be applied and rolled back in the development environment, with a matching snapshot.
- Global beats remain visible to every player; a private AI beat is visible only to its owner in display, loading, saving, and choice flows.
- Constraints prevent an AI beat from having no owner and preserve the `SequenceOrder` rule for consequences.
- A short decision record defines the narrative-log design, player deletion behavior, and `SessionContext` update policy.

### Dependencies

None. The narrative-log design must be decided before finalizing `GenerationLogId` or the migration.

---

## Task 2 — Narrative AI Service Contract, Client, and Deterministic Validation

**Objective:** Create a controlled boundary between .NET and the FastAPI service so its output is constrained data that can be checked, rather than a source of game decisions.

### Required Changes

- **Typed DTOs in Application:** Design a request containing only the required trigger/generation type, player/shift/concept/rank, anchor beat and selected text for branching, context summary, and fallback key. Design a typed response for `StoryBeat` and 1–4 choices, with `InjectPosition` when needed for consequences. Do not send account or contact information that the model does not need.
- **Service contract:** Add `IAiNarrativeClient` and an independent HTTP client for the FastAPI `/generate` and `/repair` endpoints, matching the agreed contract. Keep the side-task client and its behavior unchanged.
- **Configuration and resilience:** Add endpoint, timeout, request-size, and response-size settings to options/configuration, with cancellation-token support. Use a resilience policy compatible with the .NET version and packages already in the project; verify the project files before assuming Polly or adding a package. Separate the immediate-branch timeout from the background-job timeout.
- **Contract mapping:** Map DTOs to domain entities only after validation. Do not let the response choose `PlayerId` or `IsEvaluateable`, or alter gate/assessment state; .NET enforces ownership, `IsAiGenerated=true`, and `IsEvaluateable=false`.
- **`DeterministicNarrativeValidator`:** Implement a validator in Application (separating pure rules where useful for testing) to check:
  - Choice count from 1–4, unique contiguous indices starting at 1, and text fields within length limits.
  - Allowed `ChoiceTier`, `BeatApp`, `BeatType`, and `InjectPosition` values, and at least one `Debt` or `Mistake` choice when generating a deferred consequence.
  - Valid `ContentJson` and `DesktopEvent` shapes, and application names/fields actually supported by LoopOS.
  - `SequenceOrder == null` for consequences, and no ability for generated content to modify curriculum or task/test data.
  - Every generated choice has `IsEvaluateable=false`, regardless of the response.
- **Repair:** Implement one explicit repair protocol: .NET sends validator errors to `/repair` once within the request budget, then validates the repaired result again. Do not allow a repeated repair loop inside both the client and service.
- **Tests:** Add validator, DTO-mapping, and HTTP-contract tests (success, invalid JSON, HTTP rejection, timeout, cancellation), using mocks/contract fixtures. Mock tests do not prove actual FastAPI behavior.

### Deliverables and Acceptance Criteria

- A versioned request/response contract agreed with the FastAPI service and documented with JSON examples.
- An AI response cannot make a choice evaluateable or introduce a disallowed tier/app.
- The validator produces stable diagnostics suitable for a repair request and logging.
- The client observes a bounded timeout and supports cancellation, with settings separate from the side-task client.

### Dependencies

Requires the narrative-log decision from Task 1. The contract and validator can be developed in parallel with database design; final integration depends on the FastAPI contract being fixed.

---

## Task 3 — Runtime Orchestration, Deferred Consequences, Immediate Branching, and Fallback

**Objective:** Connect player choices to safe, recoverable generation, with atomic consequence persistence and a fixed fallback when AI is unavailable.

### Required Changes

- **`NarrativeRuntimeOrchestrator`:** Add a service to coordinate context assembly from the player, shift, `ConceptMasterySnapshot`, `PlayerShiftProgress.SessionContext`, anchor, and choice; call `/generate`; run the validator; attempt `/repair` once for structural errors; enforce scope invariants; then persist or use fallback. Make provider selection and timeout configurable.
- **Synchronous branching:** Define explicit anchors (a flag/type/stable key on a manually authored beat); do not make every beat a generation point. After a choice at an anchor, create a player-specific follow-up beat and include it in that player’s narrative flow. Enforce the response-time limit and return a curated static fallback on timeout, rejection, or validation failure. Update `PlayerSave` and narrative recovery so they work with an owned beat.
- **Deferred consequences:** For an eligible debt/mistake choice, schedule a Hangfire job with only the necessary identifiers. Add `GenerateDynamicConsequenceJob` to use the orchestrator/client and generate a beat for the target shift or persist a fallback. Do not enqueue a consequence for an ineligible choice, and do not pass untrusted player-controlled payloads to jobs.
- **Atomic persistence:** Persist `StoryBeat`, then `Consequence`, then `ConsequenceQueue` in one PostgreSQL transaction through a boundary with clear transaction ownership. Review Hangfire retry behavior to prevent duplicate rows or queues; define a suitable idempotency key/uniqueness constraint for the request-to-result association. Mark the queue `fired` on delivery according to the existing flow, and only after preparing the response successfully.
- **Consequence display:** Extend the beat merge in `StartShift` to include global beats and beats owned by the player, while ensuring a private queue belonging to another player cannot fire. Review ordering when multiple player-specific beats exist and ensure compatibility with `PlayerSave`.
- **Assessment and analytics:** Do not publish assessment events for non-evaluateable generated choices. Record generation, repair, fallback, and latency outcomes in a redacted form; update the context summary after meaningful events without allowing unbounded growth.
- **Operations:** Add settings and metrics for success, failure/timeout, fallback, repair, and P50/P95 latency, plus post-run administrative audit logging. Do not add a broker; use existing Hangfire.
- **Integration and acceptance tests:** Test the full choice → job → beats/queue → next shift start journey, immediate branching, timeout, database failure, job re-execution, and player isolation. Test against real PostgreSQL to prove constraints and transaction behavior; mocks alone do not prove atomicity.

### Deliverables and Acceptance Criteria

- A dynamic choice does not change `GateAttempts` or mastery, whether AI succeeds or fallback is used.
- If FastAPI is unavailable, gameplay continues through a fixed fallback, without an unhandled error or partial beat.
- Consequence persistence is all-or-nothing (`StoryBeat` + `Consequence` + `ConsequenceQueue`).
- Re-executing a job does not create duplicate consequences, and a player cannot read/save/select another player’s content.
- Actual latency is measured; the SLA is set after benchmarking the model provider. The reference’s 3.5-second figure is not fixed as a decision before measurement.

### Dependencies

Tasks 1 and 2 are complete, and the FastAPI contract, authored fallbacks, and anchor criteria are defined. This is an integration task and requires coordination with the Python service team and the frontend that displays the typing indicator and new beats.

---

## Proposed Sequence

1. **Task 1:** Decide the narrative log, constraints, and content isolation, then create the migration.
2. **Task 2:** Finalize the contract, DTOs, validator, and client; independent parts can be developed alongside Task 1 design.
3. **Task 3:** Integrate synchronous and deferred flows, then benchmark and run PostgreSQL and end-to-end tests.

## Outside the Scope of This Plan

- Generating or changing curriculum, learning objectives, practice tasks, test cases, gate criteria, or mastery assessment.
- Building the Python service itself; the attached reference specifies separate AI-team tasks, and the contract must be coordinated with that team.
- Changing the model provider or selecting a production SLA before measuring latency and cost.
