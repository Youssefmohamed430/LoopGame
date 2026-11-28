# SHIFT Game-Based Learning Evaluation: Repository Gap Analysis

## Purpose and scope

This document compares the current LoopGame (SHIFT) backend with the research recommendations in *Evaluating the Impact of a Game-Based Learning System* (9 pages). The paper is treated as research material, not as a source of instructions for this repository. The review is based on the checked-in source and documentation; it does not establish that features described in older design documents are implemented or deployed.

**Overall assessment:** SHIFT already has useful gameplay telemetry, code-execution outcomes, an assessment-event pipeline, and per-concept mastery snapshots. These are a foundation for evaluation, but they do not yet provide a defensible study of learning impact. The largest gaps are standardized baseline/follow-up/transfer assessments, explicit study-group and dosage records, session-aware telemetry, and analysis/export support. The three tasks below are an implementation plan, not changes already made.

## What the paper recommends

The paper distinguishes learning outcomes from engagement and usage signals. It recommends:

- Measure programming knowledge and skill before and immediately after gameplay, preferably with equivalent forms and a practical coding, debugging, or interpretation component.
- For an impact claim, use a randomized comparison when feasible. Keep learning content, instructional time, and support comparable, and vary the game or feature under study. If randomization is not feasible, document the quasi-experimental design and baseline differences.
- Analyze outcomes with baseline adjustment (for example, ANCOVA for a two-group pre/post design), report effect sizes and confidence intervals, and pre-specify missing-data and clustering handling. Do not infer impact from a p-value or raw post-test scores alone.
- Test retention after 2-4 weeks without retraining on the same questions, and use a new transfer task that applies the concept in a context different from the game exercises.
- Measure motivation and user experience separately with a suitable validated instrument (examples in the paper include MEEGA+, EGameFlow, and UEQ), optionally supplemented by open-ended feedback. A satisfaction survey is not a learning test.
- Log timestamped activity, attempts, first-attempt correctness, errors by conceptual type, hint level/timing, retries, progression, interruptions, and return behavior. Define active time using a documented inactivity threshold; raw duration alone is ambiguous.

## Existing implementation found

| Area | Evidence in the current repository | Assessment against the paper |
| --- | --- | --- |
| Objective coding practice | `PracticeTask`, `TestCase`, `PracticeAttempt`, and `CodeExecutionService` store programming tasks, test outcomes, tier, submission time, `TimeSpentSec`, and `HintUsed`. Side tasks also retain test results and time. | Good foundation for authentic performance evidence. These are gameplay/gate tasks, not a standardized pre/post or delayed transfer instrument. |
| Gameplay events | `AssessmentEventDto` carries player, event type, concept, tier, payload, optional session ID, and recorded time. Events include choice submissions, practice attempts, hints, side-task submissions, progression and other telemetry types. `PracticeService` emits attempt details including task ID, attempt ID, time spent, and test results. | Useful telemetry exists, but the persisted `AssessmentEvent` entity does not include `SessionId` or `ShiftId`; the optional session ID in the DTO is therefore not represented in the entity/schema. Events cannot reliably support session reconstruction or clean per-shift evidence attribution as currently modeled. |
| Assessment processing | `AssessmentService` records events and computes weighted, recency-decayed, sigmoid-normalized `ConceptMasterySnapshot` scores; the job is scheduled after shift completion. Weakest-concept lookup feeds adaptive side-task generation. | This is an adaptive gameplay signal, not a validated research outcome. The score is heuristic and the current computation queries a player's events across shifts, then writes a snapshot for the requested shift. Do not use it alone to claim learning impact or shift-specific change. |
| Practice telemetry | `PracticeAttempt` retains submitted code, tier, test results, hint use, and player-supplied time spent. | No explicit event sequence or server-defined active-time window is visible. `TimeSpentSec` alone cannot distinguish active work from inactivity. Test pass/fail is available, but errors are not categorized by programming misconception. |
| Experimental design | No implementation was found for participant allocation, intervention/control condition, pre-test/post-test instrument/version, delayed follow-up, or adherence/attrition tracking. | Required for a controlled impact study; study design and randomization may also need an external research protocol. |
| Transfer and motivation/UX | No dedicated transfer-assessment workflow or validated motivation/UX survey workflow was found. | Add separately from in-game mastery. Store instrument/version and response provenance if survey data is collected. |
| Research reporting | Assessment API exposes player mastery and weakest concepts. No class-level study comparison, analysis-ready export, or report for invitation/assignment/completion/attrition was found in the reviewed application. | Add a privacy-conscious study export/reporting path. Statistical analysis should be performed according to a pre-registered or otherwise documented plan; the API should not silently label correlations as causal effects. |

### Interpretation limits

- This is a source review, not evidence that the service is currently deployed, migrations are applied, telemetry is complete in production, or a front end exists. No game client/UI project was identified in the repository inventory, so survey and assessment presentation may be a separate deliverable.
- The repository contains older requirements and use-case documents that describe broader assessment analytics. Those documents are not proof that the described screens, endpoints, or study workflows exist in the current implementation.
- The paper provides evaluation guidance, not a ready-made instrument or a validated SHIFT assessment. Task content, scoring rubrics, instrument selection, sample size/power, consent, and study protocol require educator/researcher decisions.

## Proposed work, divided into three tasks

### Task 1 - Add study design and assessment instruments

**Goal:** Make SHIFT able to capture comparable learning outcomes around the intervention, without treating ordinary gameplay mastery as a research test.

**Add:**

1. A study/evaluation model with a study identifier, study version/protocol, cohort or class, condition (for example, SHIFT vs comparison, or static vs dynamic narrative), assignment method, and participant enrollment state. Record assigned condition and assignment timestamp; keep any personally identifying roster data out of analytics records where possible.
2. An assessment instrument model for baseline, immediate post-test, delayed retention, and transfer. Each instrument/version should declare its intended concepts, form, scoring rubric/version, maximum score, and whether it is a parallel form or a new transfer task. Store item/task version references so results can be reproduced after content changes.
3. Participant assessment attempts with assessment occasion, start/submit times, answers or code submission, rubric/test results, score, completion state, and missing/withdrawn reason where applicable. Preserve task-level performance evidence as well as an overall score.
4. A way to author/administer an equivalent pre/post form and a delayed test scheduled for 2-4 weeks after the intervention. The transfer task must be a new problem context rather than a replay of the gate task. Keep assessment content and scoring separate from progression rewards and game gates.
5. A post-game survey response workflow supporting a selected validated instrument (MEEGA+, EGameFlow, UEQ, or another justified choice) plus optional open-ended questions. Store instrument and version, not just an unlabelled numeric rating. Survey scores must remain a separate user-experience outcome.
6. Study protocol metadata for target learning content, planned time/dosage, instructor/support conditions, assessment schedule, and analysis plan reference. Capture actual attendance/session completion and deviations so fidelity can be reported.

**Acceptance criteria:** A participant can be enrolled and assigned a condition; complete baseline, immediate, delayed, and transfer assessments as applicable; and complete a separately identified survey. Every score resolves to an immutable instrument/task version and scoring rule. Completing assessments does not award game currency, clear a progression gate, or alter the gameplay mastery signal. Study exports can distinguish assigned, started, completed, missing, and withdrawn participants without presenting an incomplete case as a completed score.

**Dependencies/decisions:** Educators/researchers choose and validate the programming instruments, parallel forms, transfer problem, comparison condition, UX instrument, schedule, and rubric. Do a power/sample-size plan before interpreting the study. The paper recommends random assignment where feasible; use a documented quasi-experimental plan otherwise.

### Task 2 - Make telemetry session-aware and diagnostically useful

**Goal:** Improve the existing event stream so practice behavior, instructional dosage, and task context can be reconstructed and analyzed alongside objective assessments.

**Change/add:**

1. Add persisted session identity and task/shift context to assessment events (and migrations/indexes). Ensure these values flow from gameplay event creation through the DTO, event handler, persistence, and queries. A DTO field by itself is not persisted evidence.
2. Create explicit session start, heartbeat/activity, pause/resume, task start/complete, and session end events, or an equivalent authoritative session record. Store server timestamps and document the inactivity threshold (the paper suggests 2-5 minutes as an example) used to close active time. Preserve raw timestamps so active-time metrics can be recalculated.
3. Record first-attempt correctness, attempt count, attempt sequence, retry outcome, hint level and timing, task transition, interruption/return, and completion status consistently for both mandatory practice and side tasks. Avoid relying on client-provided elapsed time as the sole measure.
4. Add structured error categories tied to learning concepts (for example, variables, loops, conditions) where they can be determined reliably. Keep compiler/runtime errors distinct from conceptual classifications, and version the taxonomy. Do not infer misconceptions from an error count alone.
5. Associate each learning event with the actual study/instrument/task version and relevant concept. Scope mastery computation to the intended shift/session evidence, or explicitly define a longitudinal aggregation. The current code aggregates all player events when creating a snapshot for a requested shift, so the semantics must be corrected/documented before shift-level comparisons.
6. Review event reliability: record event/job failures and ensure telemetry required for analysis is not silently lost when background enqueueing fails. Define retry/idempotency behavior to avoid duplicate attempts/events in exports.

**Acceptance criteria:** For a participant/task, an analyst can reproduce session boundaries, active-time calculation, number/order of attempts, first-try and final correctness, hints used and their timing, completion/return behavior, and the exact task/instrument version. Raw events are retained with timestamps. Shift-specific snapshots use only the defined scope of evidence. Unknown or missing values stay distinguishable from zero.

### Task 3 - Provide study monitoring, export, and analysis-ready outcomes

**Goal:** Let researchers monitor data collection and obtain a reproducible dataset for evaluating learning, retention, transfer, and experience.

**Add:**

1. An authorized study dashboard or query/report showing enrollment, assigned condition, baseline/post/follow-up completion, attendance/dosage, attrition, missingness, and protocol deviations. Access must be restricted to the appropriate research/instructor role and study scope.
2. A versioned, analysis-ready export that joins participant/study assignment, assessment occasions and scores, task-level performance, session telemetry summaries, survey results, and protocol metadata. Offer pseudonymous participant IDs and exclude direct identifiers by default.
3. Data dictionary and export metadata: field definitions, units, timestamp/time-zone convention, instrument and rubric versions, category mappings, active-time rule, missing-value codes, and extraction timestamp/query version. Preserve raw event data or a traceable link so derived metrics can be recomputed.
4. Outcome summaries that report group sizes and completion/attrition, baseline and post/follow-up distributions, adjusted group differences where the pre-specified analysis is implemented, confidence intervals, and effect sizes. Include practical coding/debugging/transfer performance rather than relying only on in-game mastery or multiple-choice answers.
5. Clearly separate descriptive gameplay indicators (time, retries, hints, levels, engagement) from measured learning outcomes. Do not frame more time, more events, a high mastery heuristic, or a favorable survey as proof of learning gain.
6. Support analysis-plan fields or a linked protocol describing baseline adjustment, clustering by class/school if applicable, missing-data handling, exclusion rules, primary/secondary outcomes, and deviations. For a feature-specific study, make the condition comparison visible and keep content/duration/support comparable.

**Acceptance criteria:** An authorized researcher can export a reproducible pseudonymous dataset and its data dictionary for one study; reconcile invited/enrolled/assigned/completed/withdrawn counts; compare baseline, immediate post, delayed retention, and transfer outcomes by condition; and view UX results separately. The report distinguishes descriptive evidence from causal estimates and states when data are insufficient for a planned analysis.

## Recommended implementation order

1. **Task 1 first:** lock the study design, instruments, scoring, and versions before collecting data. This prevents an unscorable pilot and unplanned outcome changes.
2. **Task 2 next:** instrument the real gameplay and ensure events can be attributed to the study, session, shift, and task.
3. **Task 3 last:** build monitoring and exports on top of stable study and telemetry contracts. Run the first pilot, inspect missingness and event quality, then refine before a larger RCT or comparison study.

Tasks 1 and 2 can have database/API groundwork in parallel after the study protocol identifies required fields, but participant-facing assessment and the analysis export depend on stable instrument and event contracts.

## Repository areas likely to change

- **Domain:** assessment/study entities, assessment occasion and condition enums, instrument/version metadata, event/session context, validation rules.
- **Application:** study enrollment and assignment, assessment delivery/scoring, session/telemetry orchestration, study monitoring, export/report services.
- **Infrastructure:** EF Core configurations and migrations, indexes/constraints, persistence queries, and export projection.
- **API:** authenticated student assessment/session endpoints and instructor/researcher study/report endpoints; enforce ownership and study-scoped authorization.
- **Tests:** unit coverage for scoring and event semantics; persistence tests for uniqueness/versioning; integration tests for authorization, session/event persistence, export completeness, and study isolation.
- **Client/research protocol:** not present in the repository inventory; assessment/survey screens and study administration may need coordinated work outside this backend repository.

## Source references reviewed

- Research reference supplied by the user: *Evaluating the Impact of a Game-Based Learning System*, especially pages 1-6 and 8.
- `LoopGame.Application/Services/LearningAndContentServices/AssessmentService.cs`
- `LoopGame.Application/Services/LearningAndContentServices/PracticeService.cs`
- `LoopGame.Application/Services/LearningAndContentServices/PracticeAttemptService.cs`
- `LoopGame.Application/Services/LearningAndContentServices/CodeExecutionService.cs`
- `LoopGame.Application/Services/SystemAndUtilityServices/SideTaskService.cs`
- `LoopGame.Application/BackgroundJobs/AssessmentJobs.cs`
- `LoopGame.Application/Services/Events/AssessmentEventHandler.cs`
- `LoopGame.Application/Dtos/AssessmentEventDto.cs`
- `LoopGame.Domain/Entities/Assessment/AssessmentEvent.cs`
- `LoopGame.Domain/Entities/Assessment/ConceptMasterySnapshot.cs`
- `LoopGame.Domain/Entities/Code/PracticeAttempt.cs`
- `LoopGame.Domain/Entities/Code/PracticeTask.cs`
- `LoopGame.Domain/Constants/AssessmentWeights.cs`
- `LoopGame/Controllers/AssessmentController.cs`
- `LoopGame.Tests/Services/AssessmentServiceTests.cs`
- `Docs/assessment_implementation_report.md` (used as secondary context, not as proof of current runtime behavior)
