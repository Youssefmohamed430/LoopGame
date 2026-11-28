# Runtime AI Architecture & Implementation Plan: Player-Time Narrative Generation & System Integration

**Project**: LoopGame (SHIFT)  
**Document Version**: 1.0.0 (Consolidated Final Specification)  
**Target Systems**: .NET 9.0 Clean Architecture Game Backend & Python FastAPI AI Microservice  
**Status**: Official Architectural Reference & Implementation Blueprint  

---

## 1. Executive Summary

### 1.1 Mission & Architectural Vision
This document establishes the official engineering architecture and cross-team implementation plan for integrating **runtime, player-adaptive narrative generation** into the **LoopGame (SHIFT)** educational gaming platform. 

The primary objective is to transition from static, manually authored narrative delivery to a **hybrid generative architecture** where the game dynamically synthesizes personalized **Story Beats** and interactive **Choices** during gameplay. This runtime generation adapts dynamically to the player's historical choices, current workstation state, and demonstrated concept mastery in the simulated **LoopOS** desktop environment.

### 1.2 Core Architectural Decisions
1. **Curriculum Backbone Invariance**: Core pedagogical structures (chapters, shifts, concept tags, practice coding tasks, test cases, and progression gates) remain 100% human-authored and deterministic. AI generation is strictly confined to dynamic consequence delivery, in-shift branching dialogues, and personalized contextual reactions.
2. **Strict System Separation**:
   - **.NET 9 Game Backend**: Supreme authority on player state, session progress, relational persistence, deterministic game invariant validation, retry budgeting, and fallback switching.
   - **Python FastAPI Service**: Stateless AI inference engine managing prompt templates, LLM provider gateways, structured JSON decoding, Pydantic schema validation, and atomic single-pass AI repairs. FastAPI possesses **zero database credentials or access**.
3. **Unified Single-Loop Orchestration**: .NET coordinates the entire generation lifecycle. FastAPI executes single-operation generative tasks (`/generate`) and single-operation targeted repairs (`/repair`). There are no nested or split-brain retry loops.
4. **Assessment Isolation & Safety (MVP)**: All runtime-generated choices are hardcoded to `IsEvaluateable = false`. They provide rich roleplay, narrative agency, immediate feedback, and consequence chaining, but are barred from altering `ConceptMasterySnapshot` scores or incrementing `GateAttempts`.
5. **Relational Data Integrity via Scoped Ownership**: Extends the existing `StoryBeat` entity with a nullable `PlayerId` (`Option A`). Global human-authored beats remain `PlayerId = null`; AI-generated beats are bound to `PlayerId = <id>`. Existing foreign key relationships with `Choice`, `PlayerChoice`, and `PlayerSave` remain preserved.
6. **Transactional 3-Tier Consequence Persistence**: Enqueuing deferred AI consequences executes atomically: `StoryBeat` → `Consequence` → `ConsequenceQueue` within a single PostgreSQL database transaction.
7. **Infrastructure Reuse**: Eliminates speculative messaging brokers (e.g. RabbitMQ/Kafka). Asynchronous generation fully leverages the existing, operational **Hangfire** engine and PostgreSQL job storage already active in the repository.
8. **Scholarly Adaptation**: Formally categorizes runtime generation as an **Engineering Adaptation of the Literature Review's Approach 1 (Hybrid Constrained LLM Generation)**. Synchronous pre-publication human review is adapted into human-authored structural anchors, deterministic automated validation gates, circuit-breaker fallbacks, and post-hoc administrative audit logging.

---

## 2. Existing System Analysis

### 2.1 Solution Structure & Tech Stack
The backend solution is located at `LoopGame/LoopGame.sln`, targeting **.NET 9.0 (C# 13)** across four modular layers adhering to Clean Architecture and Domain-Driven Design (DDD):

```
┌─────────────────────────────────────────────────────────────┐
│                 Presentation (LoopGame API)                 │
│   Controllers, JWT Authentication, OpenAPI, Exception Filters│
└──────────────────────────────┬──────────────────────────────┘
                               │
┌──────────────────────────────▼──────────────────────────────┐
│             Application (LoopGame.Application)              │
│   Services, DTOs, InProcessEventPublisher, Hangfire Jobs    │
└──────────────────────────────┬──────────────────────────────┘
                               │
┌──────────────────────────────▼──────────────────────────────┐
│                 Domain (LoopGame.Domain)                    │
│   Entities, Enums, Value Objects, Domain Errors, Result<T>  │
└──────────────────────────────▲──────────────────────────────┘
                               │
┌──────────────────────────────┴──────────────────────────────┐
│           Infrastructure (LoopGame.Infrastructure)          │
│   EF Core 9, PostgreSQL (Npgsql), Repositories, Migrations  │
└─────────────────────────────────────────────────────────────┘
```

Ancillary services include:
- **`CodeRunner`**: Standalone ASP.NET Core service executing C code inside Docker containers (`shift-c-runner:latest`).
- **`LoopGame.Tests`**: Unit and integration test suite using xUnit, Moq, and FluentAssertions.

### 2.2 Narrative & Gameplay Domain Models
The narrative lifecycle is defined by four interconnected entities in `LoopGame.Domain`:

1. **`Shift`** (`LoopGame.Domain/Entities/Narrative/Shift.cs`):
   - Represents a workday chapter tied to a specific `Concept` enum (e.g. `Variables`, `Conditionals`, `Loops`, `Pointers`).
   - Contains `NumberOfTasks`, `IsCapstone`, and optional `ShiftUnlockCondition` (JSON).
2. **`StoryBeat`** (`LoopGame.Domain/Entities/Narrative/StoryBeat.cs`):
   - Atomic narrative delivery unit rendered in LoopOS desktop apps (`BeatApp`: `Chat`, `Terminal`, `Email`, `CodeEditor`, `Browser`).
   - `ContentJson` (`LoopGame.Domain/ValueObjects/StoryBeatContent.cs`): Rich payload storing text, avatar, sound effects, and preview choice buttons (`BeatChoicePreview`).
   - `DesktopEvent` (`LoopGame.Domain/ValueObjects/DesktopEvent.cs`): Declarative OS side-effects (`event_type`, `app_name`, `notification_title`, `payload`).
   - `SequenceOrder`: Integer order for narrative beats; **strictly null for consequence beats** enforced by check constraint `CHK_Beat_SequenceOrder` (`LoopGame.Infrastructure/Persistence/Configurations/StoryBeatConfiguration.cs#L63-L65`).
3. **`Choice`** (`LoopGame.Domain/Entities/Narrative/Choice.cs`):
   - Interactive options (1–4 per beat) tied to `ChoiceTier` (`LoopGame.Domain/Enums/ChoiceTier.cs`): `Ideal = 1`, `Acceptable = 2`, `Debt = 3`, `Mistake = 4`.
   - Links optionally to `ConsequenceId`, holds `ImmediateFeedback`, and specifies `IsEvaluateable`.
4. **`Consequence` & `ConsequenceQueue`** (`LoopGame.Domain/Entities/Narrative/Consequence.cs` & `LoopGame.Domain/Entities/Player/ConsequenceQueue.cs`):
   - `Consequence` is a 1:1 pointer to a `StoryBeat` specifying `InjectPosition` (`'start'` or `'end'`).
   - `ConsequenceQueue` maps a player to a pending consequence (`Status`: `pending`, `fired`, `dismissed`).

### 2.3 Existing Runtime Narrative Flow
In `LoopGame.Application/Services/LearningAndContentServices/NarrativeService.cs`:
- **`StartShift(playerId)`** (`#L17-L91`):
  1. Validates player and fetches `Shift` for `player.CurrentShiftId`.
  2. Queries static narrative beats: `GetNarrativeBeats(shift.ShiftId)`.
  3. Queries pending consequences: `GetPendingConsequences(playerId, shift.ShiftId)`.
  4. Marks queues `Status = fired` with `FiredAt = UtcNow`.
  5. Merges: `[Start Consequences] -> [Standard Narrative Beats] -> [End Consequences]`.
  6. Manages `PlayerShiftProgress` and `PlayerSave`.
- **`SubmitChoice(choiceId, playerId)`** (`ChoiceService.cs#L169-L220`):
  1. Records immutable `PlayerChoice`.
  2. If `choice.ConsequenceId != null`, inserts `ConsequenceQueue` row (`Status = pending`).
  3. If `choice.IsEvaluateable == true`, increments `playerProgress.GateAttempts++` and fires `GameEventDto` (`EventType = "choice_submission"`).
  4. In `AssessmentService.cs#L226`, choice submissions award `AssessmentWeights.ChoiceIdeal` (1.5 mastery points).

### 2.4 Existing AI Client & Background Infrastructure
- **Existing AI Service**: Configured in `appsettings.json` and registered via `AddHttpClient<IAiSideTaskClient, AiSideTaskHttpClient>` in `DependencyInjection.cs#L48-L54`, targeting `http://localhost:8000`. Used exclusively for generating optional coding side tasks.
- **Hangfire**: Fully integrated in `Program.cs#L63-L73` with PostgreSQL storage (`Hangfire.PostgreSql`) and active background workers (`builder.Services.AddHangfireServer()`). Used by `AssessmentJobs` and `SideTaskGenerationJobs`.
- **Event Bus**: In-memory event dispatching via `IEventPublisher` (`InProcessEventPublisher.cs`), delivering telemetry asynchronously to Hangfire handlers.

---

## 3. Functional Requirements and Runtime Generation Scope

```
┌────────────────────────────────────────────────────────────────────────────────────────┐
│                          CURRICULUM VS GENERATION BOUNDARY                             │
├───────────────────────────────────────────┬────────────────────────────────────────────┤
│     HUMAN-AUTHORED CURRICULUM CORE        │         RUNTIME AI GENERATION SCOPE        │
├───────────────────────────────────────────┼────────────────────────────────────────────┤
│ • Chapter & Shift sequence (1 to N)       │ • Dynamic Consequence Beats                │
│ • ConceptTag & Learning Objectives        │ • Dynamic Follow-up Branching Beats        │
│ • Mandatory PracticeTasks & C TestCases   │ • Adaptive Narrative Choices (1 to 4)      │
│ • Progression Gates (Clearance Criteria)  │ • In-character NPC dialogue variations     │
│ • Master Fallback Story Beats             │ • Desktop OS notifications & alerts        │
└───────────────────────────────────────────┴────────────────────────────────────────────┘
```

### 3.1 Runtime Generation Triggers

#### Trigger 1: Dynamic Consequence Generation (Deferred Across Shifts)
- **Initiator**: Player selects a choice associated with architectural debt or bugs (`ChoiceTier.Debt` or `ChoiceTier.Mistake`).
- **Execution Mode**: **Asynchronous (Background Hangfire Job)**.
- **Payload**: Synthesizes a dedicated consequence `StoryBeat` delivered via `Email` or `Terminal` in the target shift (e.g. Shift N+1), complete with desktop notifications and follow-up choices.
- **Player Latency**: Effectively zero. The player continues their current shift while Hangfire prepares the consequence for the next workday.

#### Trigger 2: Dynamic Branching Generation (Immediate In-Shift Divergence)
- **Initiator**: Player reaches a designated dynamic narrative anchor beat and submits a choice.
- **Execution Mode**: **Synchronous HTTP (with Strict Circuit-Breaker SLA)**.
- **Payload**: Synthesizes the immediate next `StoryBeat` (e.g. Tech Lead's direct message in `ChatLoop`) reflecting the choice just made, along with 2 to 3 contextual follow-up choices.
- **Player Latency**: Bounded by an empirical SLA (P95 + 500 ms, approx. 3.5 s target) masked by client-side typing indicators in LoopOS.

### 3.2 Personalized Player Context Assembly
To ensure narrative continuity without token bloat, .NET assembles a compact context payload:
- **Player Progression**: Current `PlayerRank` (`Junior`, `Mid`, `Senior`), current chapter and shift numbers.
- **Pedagogical Status**: Current `ConceptTag` and list of weakest concepts derived from `ConceptMasterySnapshot`.
- **Narrative Anchor**: Text of the triggering beat, chosen option text, and NPC persona.
- **Rolling Context Summary**: A rolling 2-sentence summary stored in `PlayerShiftProgress.SessionContext` capturing pivotal past player actions (under 120 tokens).

### 3.3 MVP Boundaries vs. Future Extensions
- **MVP Scope**:
  1. Asynchronous generation and enqueuing of deferred dynamic consequence beats.
  2. Synchronous generation of immediate follow-up branching beats at designated anchor points.
  3. Strict `IsEvaluateable = false` safety policy on all generated choices.
  4. Robust fallback to static curated beats on timeout or validation exhaustion.
- **Future Extensions (Post-MVP)**:
  1. Contextual coding hints delivered via interactive chat when a student fails practice tests repeatedly.
  2. Semantic rubric-based evaluation permitting AI choices to influence concept mastery.
  3. Dynamic audio sound-effect selection and generative avatar rendering.

---

## 4. Final Runtime Architecture

```
┌─────────────────────────────────────────────────────────────────────────────────────────────────┐
│                                   SHIFT Game Runtime Architecture                               │
│                                                                                                 │
│    LoopOS Client (React)                 .NET Game Backend                      FastAPI Service │
│   ┌──────────────────────┐             ┌──────────────────────┐               ┌───────────────┐ │
│   │ Player Workstation   │             │ NarrativeRuntime     │               │ FastAPI AI    │ │
│   │  (ChatLoop, MailLoop,│ ───HTTP───> │  Orchestrator        │ ────HTTP────> │  Gateway      │ │
│   │   Terminal, Choices) │ <──JSON──── │                      │ <───JSON───── │               │ │
│   └──────────────────────┘             └───┬──────────────┬───┘               └───────┬───────┘ │
│                                            │              │                           │         │
│                                            ▼              ▼                           ▼         │
│                                     ┌─────────────┐ ┌─────────────┐             ┌─────────────┐ │
│                                     │ Deterministic│ │  Hangfire   │             │ Provider    │ │
│                                     │  Validator  │ │  Background │             │  Gateway    │ │
│                                     └─────────────┘ │   Server    │             │ (LiteLLM/   │ │
│                                            │        └──────┬──────┘             │  OpenAI)    │ │
│                                            │               │                    └──────┬──────┘ │
│                                            ▼               ▼                           │         │
│                                     ┌─────────────────────────────┐                    ▼         │
│                                     │    PostgreSQL Database      │             ┌─────────────┐ │
│                                     │  (StoryBeat, Choice, Queue, │             │ LLM Engine  │ │
│                                     │   AiGenerationLog)          │             │ (Cloud /    │ │
│                                     └─────────────────────────────┘             │  Local Qwen)│ │
│                                                                                 └─────────────┘ │
└─────────────────────────────────────────────────────────────────────────────────────────────────┘
```

### Component Responsibilities

#### 1. Presentation Layer (`NarrativeController`)
- Exposes player-facing endpoints for shift start, save, and choice submission.
- Handles authorization via JWT; enforces tenant/player ownership.
- Translates application domain `Result<T>` into HTTP responses via `ResultExtensions.ToActionResult`.

#### 2. Orchestration Layer (`NarrativeRuntimeOrchestrator`)
- Decides whether a choice submission triggers dynamic synchronous generation or enqueues a Hangfire background job.
- Coordinates the context builder, calls `AiNarrativeHttpClient`, runs deterministic validation, and initiates atomic repairs.
- Enforces execution timeouts and manages circuit breakers switching to pre-scripted fallback content.

#### 3. Deterministic Validation Engine (`DeterministicNarrativeValidator`)
- Enforces non-negotiable game rules and relational invariants on candidate beats before persistence.
- Emits structured diagnostic violation objects specifying exact failure paths and rule codes.

#### 4. FastAPI AI Service (`fastapi-service`)
- Manages versioned Jinja2 prompt templates for characters (`Sarah_TechLead`, `Dave_SysAdmin`, `Marcus_CEO`).
- Interacts with LLM providers through structured JSON completion modes.
- Executes Pydantic schema validation and safety guardrail sanitization.
- Performs atomic, single-pass surgical repairs on failed candidates.
- Collects prompt/completion token metrics, latency, and cost telemetry.

---

## 5. .NET vs. Python/FastAPI Responsibility Matrix

| Architectural Dimension | .NET 9 Game Backend (.NET Team) | Python FastAPI AI Service (AI Developer) |
| :--- | :--- | :--- |
| **Player Identity & State** | **Exclusive**: Manages authentication, player profiles, progression, and historical context. | **Forbidden**: Completely stateless; no player identifiers accepted or stored. |
| **Database & Persistence** | **Exclusive**: Sole connection to PostgreSQL; manages EF Core entities, constraints, and transactions. | **Forbidden**: Zero database access, connection strings, or ORM dependencies. |
| **Generation Triggers** | **Exclusive**: Detects when a choice or event warrants AI generation. | **Passive**: Responds only to incoming REST requests from .NET. |
| **Context Aggregation** | **Exclusive**: Extracts mastery snapshots and session summaries from PostgreSQL. | **Passive**: Receives pre-filtered semantic context strings. |
| **LLM Provider Integration** | **None**: No direct LLM SDK dependencies or API keys. | **Exclusive**: Manages model gateways, rate limits, token streaming, and API keys. |
| **Prompt Engineering** | **None**: Agnostic to prompt wording and few-shot formatting. | **Exclusive**: Authoring, versioning, and formatting of Jinja2 templates. |
| **Structural Parsing** | **Secondary**: Deserializes HTTP response into strongly-typed C# DTOs. | **Primary**: Extracts JSON from raw model output and parses via Pydantic. |
| **Domain Validation** | **Exclusive**: Enforces game rules (contiguous choice indices, valid enum tiers, sequence order). | **None**: Unaware of game progression logic or database constraints. |
| **Repair Orchestration** | **Exclusive**: Tracks retry budget, decides whether to repair, and applies timeouts. | **Atomic Execution**: Executes exactly one surgical repair pass per request. |
| **Gameplay Fallbacks** | **Exclusive**: Selects and binds pre-scripted static beats if generation fails. | **None**: Returns RFC 7807 error envelopes when inference fails. |

---

## 6. Complete Runtime Workflows

### 6.1 Dynamic Branching Narrative Flow (Synchronous)

```mermaid
sequenceDiagram
    autonumber
    actor Player as Player (LoopOS)
    participant API as NarrativeController (.NET)
    participant ChoiceSvc as ChoiceService (.NET)
    participant Orch as NarrativeRuntimeOrchestrator (.NET)
    participant FastApi as FastAPI AI Gateway (Python)
    participant LLM as LLM Provider
    participant Val as DeterministicValidator (.NET)
    participant DB as PostgreSQL Database

    Player->>API: POST /choices/{choiceId}/submit
    API->>ChoiceSvc: SubmitChoice(choiceId, playerId)
    ChoiceSvc->>DB: INSERT PlayerChoice (Immutable)
    
    alt Trigger Dynamic In-Shift Branch (Synchronous SLA)
        ChoiceSvc->>Orch: GenerateImmediateNextBeat(playerId, choiceId)
        Orch->>FastApi: POST /api/v1/narrative/generate (with CancellationToken)
        FastApi->>LLM: Generate with Jinja2 Prompt + Schema
        LLM-->>FastApi: Candidate JSON
        FastApi-->>Orch: 200 OK (CandidateBeatDto)
        
        Orch->>Val: ValidateBeat(CandidateBeatDto)
        alt Candidate Valid
            Val-->>Orch: ValidationResult.Success()
            Orch->>DB: INSERT StoryBeat (PlayerId=1042, IsAiGenerated=true)
            Orch->>DB: INSERT Choices (Derived, IsEvaluateable=false)
            Orch-->>ChoiceSvc: NextBeatDto
        else Candidate Invalid (Single Repair Pass)
            Val-->>Orch: ValidationResult.Failed(Diagnostics)
            Orch->>FastApi: POST /api/v1/narrative/repair (Candidate + Diagnostics)
            FastApi->>LLM: Targeted Surgical Patch Prompt
            LLM-->>FastApi: Repaired JSON
            FastApi-->>Orch: 200 OK (RepairedCandidateBeatDto)
            Orch->>Val: ValidateBeat(RepairedCandidateBeatDto)
            alt Repair Valid
                Val-->>Orch: ValidationResult.Success()
                Orch->>DB: INSERT StoryBeat + Choices
                Orch-->>ChoiceSvc: NextBeatDto
            else Repair Failed or Timeout Tripped
                Val-->>Orch: ValidationResult.Failed()
                Note over Orch,DB: Circuit Breaker: Fallback to Curated Static Beat
                Orch->>DB: Fetch Curated Static Fallback Beat
                DB-->>Orch: Fallback BeatDto
                Orch-->>ChoiceSvc: Fallback BeatDto
            end
        end
        ChoiceSvc-->>API: Result.Success(NextBeatDto)
        API-->>Player: 200 OK (Renders next dynamic beat in LoopOS)

    else Standard Static Path
        ChoiceSvc-->>API: Result.Success(ChoiceDto)
        API-->>Player: 200 OK
    end
```

### 6.2 Deferred Dynamic Consequence Flow (Asynchronous)

```mermaid
sequenceDiagram
    autonumber
    actor Player as Player (LoopOS)
    participant API as NarrativeController (.NET)
    participant ChoiceSvc as ChoiceService (.NET)
    participant Orch as NarrativeRuntimeOrchestrator (.NET)
    participant Hangfire as Hangfire Background Server
    participant FastApi as FastAPI AI Gateway (Python)
    participant Val as DeterministicValidator (.NET)
    participant DB as PostgreSQL Database

    Player->>API: POST /choices/{choiceId}/submit (Choice with Debt/Mistake)
    API->>ChoiceSvc: SubmitChoice(choiceId, playerId)
    ChoiceSvc->>DB: INSERT PlayerChoice
    ChoiceSvc->>Hangfire: Enqueue(GenerateDynamicConsequenceJob)
    ChoiceSvc-->>API: Result.Success(ChoiceDto)
    API-->>Player: 200 OK (Instant Response - Zero Player Latency)

    Note over Hangfire,FastApi: Background Worker Execution (Target: Next Shift)
    Hangfire->>Orch: ExecuteConsequenceJobAsync(playerId, choiceId, targetShiftId)
    Orch->>FastApi: POST /api/v1/narrative/generate
    FastApi-->>Orch: Candidate Consequence JSON
    Orch->>Val: ValidateBeat(Candidate)
    
    alt Validation Succeeded
        Val-->>Orch: Valid
    else Validation Failed
        Orch->>FastApi: POST /api/v1/narrative/repair
        FastApi-->>Orch: Repaired JSON
        Orch->>Val: ValidateBeat(Repaired)
    end

    alt Overall Valid
        Orch->>DB: 1. INSERT StoryBeat (BeatType=Consequence, SequenceOrder=NULL, PlayerId=1042)
        Orch->>DB: 2. INSERT Consequence (BeatId, InjectPosition='start')
        Orch->>DB: 3. INSERT ConsequenceQueue (PlayerId=1042, ConsequenceId, Status='pending')
    else Validation Exhausted
        Note over Orch,DB: Fallback to Curated Static Consequence
        Orch->>DB: Link Static Consequence to ConsequenceQueue
    end
```

---

## 7. .NET Architecture and Implementation

### 7.1 Modifications to Existing Classes

#### 1. `StoryBeat` Entity Extension (`LoopGame.Domain/Entities/Narrative/StoryBeat.cs`)
```csharp
public class StoryBeat
{
    // Existing fields: BeatId, ShiftId, BeatKey, BeatType, SequenceOrder, App, SenderName, ContentJson, DesktopEvent, DelaySeconds, HasChoices, CreatedAt...

    // ── NEW FIELDS ────────────────────────────────────────────────────────
    /// <summary>Null for static curriculum beats; populated for player-specific dynamic beats.</summary>
    public int? PlayerId { get; set; }

    /// <summary>Indicates whether this beat was generated by an AI service.</summary>
    public bool IsAiGenerated { get; set; } = false;

    /// <summary>Optional foreign key to the audit log entry.</summary>
    public int? GenerationLogId { get; set; }

    // Navigation
    public Player.Player? Player { get; set; }
}
```

#### 2. EF Core Entity Configuration (`LoopGame.Infrastructure/Persistence/Configurations/StoryBeatConfiguration.cs`)
```csharp
// Add inside Configure(EntityTypeBuilder<StoryBeat> builder):
builder.Property(b => b.IsAiGenerated)
       .HasColumnName("is_ai_generated")
       .HasDefaultValue(false);

builder.HasOne(b => b.Player)
       .WithMany()
       .HasForeignKey(b => b.PlayerId)
       .IsRequired(false)
       .OnDelete(DeleteBehavior.Cascade);

builder.HasIndex(b => new { b.ShiftId, b.PlayerId })
       .HasDatabaseName("IX_StoryBeat_Shift_Player");
```

#### 3. Query Scoping in Services
Every player-facing read and write query must incorporate the player ownership guard:
- **`NarrativeService.GetNarrativeBeats`** (`#L698`):
  `sb => sb.ShiftId == shiftId && sb.BeatType == BeatType.Narrative && (sb.PlayerId == null || sb.PlayerId == playerId)`
- **`NarrativeService.Save`** (`#L102`):
  `b => b.BeatId == beatId && b.ShiftId == shiftId && (b.PlayerId == null || b.PlayerId == playerId)`
- **`ChoiceService.GetChoices`** (`#L37`):
  `if (player.CurrentShiftId != beat.ShiftId || (beat.PlayerId != null && beat.PlayerId != playerId)) return Result.Failure...`
- **`ChoiceService.SubmitChoice`** (`#L177`):
  `if (choice.Beat.ShiftId != player.CurrentShiftId || (choice.Beat.PlayerId != null && choice.Beat.PlayerId != PlayerId)) return Result.Failure...`

### 7.2 New .NET Components

#### 1. `INarrativeRuntimeOrchestrator` & Implementation
Location: `LoopGame.Application/Services/LearningAndContentServices/NarrativeRuntimeOrchestrator.cs`
- Coordinates synchronous in-shift generation and background consequence execution.
- Configures Polly policies for HTTP communication with FastAPI:
  - *Synchronous Call*: Configured with strict timeout token and single fallback on failure.
  - *Asynchronous Call*: Configured with 3 retries and Hangfire failure alerts.

#### 2. `IDeterministicNarrativeValidator` & Implementation
Location: `LoopGame.Application/Services/LearningAndContentServices/Validation/DeterministicNarrativeValidator.cs`
- Implements deterministic verification rules:
  - **Rule 1 (Choice Index Contiguity)**: Choices must be numbered sequentially 1, 2, …, N where 2 ≤ N ≤ 4.
  - **Rule 2 (Choice Text Boundaries)**: Every choice text must be between 2 and 500 characters.
  - **Rule 3 (Tier Enum Validity)**: Every `suggested_tier` must parse to `ChoiceTier` (`Ideal`, `Acceptable`, `Debt`, `Mistake`).
  - **Rule 4 (Desktop Event Schema)**: If `desktop_event` is present, `app_name` must be one of `MailLoop`, `ChatLoop`, `Terminal`, `CodeEditor`, `Browser`.
  - **Rule 5 (Sequence Invariance)**: If `beat_type == Consequence`, `sequence_order` must be `null`.

#### 3. `IAiNarrativeClient` & Typed HTTP Client
Location: `LoopGame.Application/Services/SystemAndUtilityServices/NarrativeAi/AiNarrativeHttpClient.cs`
- Injected via `IHttpClientFactory` registered in `DependencyInjection.cs`.
- Serializes `GenerateNarrativeRequest` and handles RFC 7807 problem details.

---

## 8. API Contracts

### 8.1 Data Minimization Principles
- No internal integer primary keys (`PlayerId`, `ChoiceId`, `BeatId`) are sent to FastAPI.
- A transient correlation token `request_id` (`UUIDv4`) tracks the operation across log streams.
- The contract contains **no duplicate choice representations**; choices are defined once under `candidate_beat.choices`.

---

### 8.2 Request: `POST /api/v1/narrative/generate`

```json
{
  "request_id": "e7b0a8f2-1c3d-4e5f-9a8b-7c6d5e4f3a2b",
  "generation_mode": "branching_choice_beat",
  "player_context": {
    "player_rank": "Junior",
    "concept_tag": "Conditionals",
    "weakest_concepts": ["Loops"],
    "current_shift_number": 2,
    "session_context_summary": "Player previously took a shortcut on boundary checks; Tech Lead Sarah warned about deployment risks."
  },
  "narrative_anchor": {
    "target_app": "ChatLoop",
    "sender_name": "Dave (SysAdmin)",
    "trigger_event": "Player committed code skipping boundary validation",
    "last_choice_text": "Push changes directly to main without PR review"
  },
  "generation_constraints": {
    "tone": "Direct, slightly exasperated, informal",
    "min_words": 20,
    "max_words": 60,
    "required_choice_count": 3
  }
}
```

---

### 8.3 Successful Response: `200 OK`

```json
{
  "request_id": "e7b0a8f2-1c3d-4e5f-9a8b-7c6d5e4f3a2b",
  "status": "success",
  "model_info": {
    "provider": "openai",
    "model_name": "gpt-4o-mini",
    "latency_ms": 780,
    "prompt_tokens": 310,
    "completion_tokens": 125,
    "cost_usd": 0.000115
  },
  "candidate_beat": {
    "app": "ChatLoop",
    "sender_name": "Dave (SysAdmin)",
    "delay_seconds": 1.5,
    "content": {
      "text": "Did you just push straight to main? The CI pipeline is red and the deployment lock is tripped. What happened?",
      "avatar": "dave_frowning",
      "sound_effect": "chat_alert_warning"
    },
    "desktop_event": {
      "event_type": "notification",
      "app_name": "ChatLoop",
      "notification_title": "Dave pinged you in #engineering",
      "payload": {
        "channel": "#engineering",
        "urgent": true
      }
    },
    "choices": [
      {
        "choice_index": 1,
        "choice_text": "Admit the mistake, check CI logs, and initiate a revert",
        "suggested_tier": "Ideal",
        "immediate_feedback": "Dave acknowledges your prompt ownership."
      },
      {
        "choice_index": 2,
        "choice_text": "Quickly commit a patch directly on main to fix the build",
        "suggested_tier": "Debt",
        "immediate_feedback": "Risky move. You avoided a revert but deepened technical debt."
      },
      {
        "choice_index": 3,
        "choice_text": "Claim the pipeline was already broken before your push",
        "suggested_tier": "Mistake",
        "immediate_feedback": "Dave checks git blame. Dishonesty damages your reputation."
      }
    ]
  }
}
```

---

### 8.4 Repair Request: `POST /api/v1/narrative/repair`

```json
{
  "request_id": "e7b0a8f2-1c3d-4e5f-9a8b-7c6d5e4f3a2b",
  "attempt_number": 1,
  "failed_candidate": {
    "app": "ChatLoop",
    "sender_name": "Dave (SysAdmin)",
    "delay_seconds": 1.5,
    "content": {
      "text": "The build is broken.",
      "avatar": "dave_frowning",
      "sound_effect": "chat_alert_warning"
    },
    "desktop_event": null,
    "choices": [
      {
        "choice_index": 1,
        "choice_text": "Fix it",
        "suggested_tier": "Ideal",
        "immediate_feedback": "OK"
      },
      {
        "choice_index": 4,
        "choice_text": "Ignore it",
        "suggested_tier": "Catastrophic",
        "immediate_feedback": "Bad"
      }
    ]
  },
  "diagnostics": [
    {
      "severity": "error",
      "rule_code": "CHOICE_INDEX_NON_CONTIGUOUS",
      "target_path": "candidate_beat.choices[1].choice_index",
      "message": "Choice index 4 is invalid. Indices must be contiguous: 1, 2."
    },
    {
      "severity": "error",
      "rule_code": "INVALID_CHOICE_TIER",
      "target_path": "candidate_beat.choices[1].suggested_tier",
      "message": "Tier 'Catastrophic' is invalid. Must be Ideal, Acceptable, Debt, or Mistake."
    }
  ]
}
```

---

### 8.5 Repair Response: `200 OK`

```json
{
  "request_id": "e7b0a8f2-1c3d-4e5f-9a8b-7c6d5e4f3a2b",
  "status": "repaired",
  "model_info": {
    "provider": "openai",
    "model_name": "gpt-4o-mini",
    "latency_ms": 510,
    "prompt_tokens": 480,
    "completion_tokens": 120,
    "cost_usd": 0.000135
  },
  "candidate_beat": {
    "app": "ChatLoop",
    "sender_name": "Dave (SysAdmin)",
    "delay_seconds": 1.5,
    "content": {
      "text": "The build is broken on main branch.",
      "avatar": "dave_frowning",
      "sound_effect": "chat_alert_warning"
    },
    "desktop_event": null,
    "choices": [
      {
        "choice_index": 1,
        "choice_text": "Fix it immediately with a clean revert",
        "suggested_tier": "Ideal",
        "immediate_feedback": "Good choice."
      },
      {
        "choice_index": 2,
        "choice_text": "Ignore Dave's message and wait for nightly build",
        "suggested_tier": "Mistake",
        "immediate_feedback": "Unacceptable negligence in a production environment."
      }
    ]
  }
}
```

---

### 8.6 Error Contract: RFC 7807 Problem Details

```json
{
  "type": "https://errors.loopgame.internal/ai/provider-rate-limit",
  "title": "LLM Provider Rate Limited",
  "status": 429,
  "detail": "Upstream OpenAI API returned HTTP 429: Token bucket exhausted.",
  "instance": "/api/v1/narrative/generate",
  "request_id": "e7b0a8f2-1c3d-4e5f-9a8b-7c6d5e4f3a2b",
  "retryable": true,
  "retry_after_seconds": 3
}
```

---

## 9. Validation and Repair Pipeline

```
Candidate Received from FastAPI
        │
        ▼
[.NET Deterministic Validator]
        │
        ├── All Rules Pass ──> [Atomic DB Persistence] ──> [Deliver to Player]
        │
        └── Violation Detected
                │
                ▼
        [Retry Budget Available?]
                │
                ├── YES ──> [POST /repair to FastAPI] ──> [Re-validate in .NET]
                │
                └── NO (or Timeout) ──> [Circuit Breaker: Static Fallback Beat]
```

### 9.1 Execution Order & Phase Separation

#### Phase 1: .NET Deterministic Domain Validation
1. **Index Contiguity Check**: Choice indices must equal [1 … N].
2. **Tier Completeness Check**: Verifies valid `ChoiceTier` enums; enforces presence of at least one `Debt` or `Mistake` choice.
3. **Desktop Event Check**: Validates `app_name` against registered LoopOS frontend clients.
4. **Sequence Constraint Check**: For consequence beats, confirms `SequenceOrder == null`.

#### Phase 2: Targeted Repair & Fallback
1. If .NET validation fails and retry count < 2, .NET dispatches `POST /repair` with exact diagnostic violations.
2. If repair succeeds, .NET commits the beat.
3. If repair fails, timeout occurs, or provider fails, .NET triggers the **Circuit Breaker**, fetching a pre-scripted static fallback beat from PostgreSQL.

---

## 10. Database and Persistence Design

### 10.1 Entity Relationship Diagram

```mermaid
erDiagram
    Player ||--o{ StoryBeat : "owns (dynamic)"
    Shift ||--o{ StoryBeat : "contains"
    StoryBeat ||--o{ Choice : "presents (1..4)"
    StoryBeat ||--o| Consequence : "derives (1:1)"
    Consequence ||--o{ ConsequenceQueue : "enqueues"
    Player ||--o{ ConsequenceQueue : "targets"
    Player ||--o{ PlayerChoice : "records selection"
    Choice ||--o{ PlayerChoice : "selected in"
    StoryBeat ||--o{ PlayerChoice : "at beat"
    Player ||--o{ PlayerSave : "checkpoints at"
    StoryBeat ||--o{ PlayerSave : "saved beat"

    StoryBeat {
        int BeatId PK
        int ShiftId FK
        string BeatKey UK
        string BeatType "narrative | consequence"
        int SequenceOrder "NULL for consequence"
        string App "ChatLoop, MailLoop, etc."
        string SenderName
        jsonb ContentJson "Text, Avatar, Choices"
        jsonb DesktopEvent "OS side-effects"
        decimal DelaySeconds
        bool HasChoices
        int PlayerId FK "Nullable (Option A)"
        bool IsAiGenerated
        timestamp CreatedAt
    }

    Choice {
        int ChoiceId PK
        int BeatId FK
        smallint ChoiceIndex "1..4"
        string ChoiceText
        string Tier "Ideal, Acceptable, Debt, Mistake"
        int ConsequenceId FK "Nullable"
        bool IsEvaluateable "FALSE for AI MVP"
        string ImmediateFeedback
    }

    Consequence {
        int ConsequenceId PK
        int BeatId FK "Unique 1:1"
        string InjectPosition "'start' | 'end'"
    }

    ConsequenceQueue {
        int QueueId PK
        int PlayerId FK
        int ConsequenceId FK
        string Status "'pending' | 'fired'"
        timestamp QueuedAt
        timestamp FiredAt
    }
```

### 10.2 Migration Specification (`AddPlayerScopedStoryBeats`)
The database migration requires:
1. Adding `PlayerId` (`int`, nullable) to `StoryBeat` with foreign key `FK_StoryBeat_Player` referencing `Player(PlayerId)` with `ON DELETE CASCADE`.
2. Adding `IsAiGenerated` (`boolean`, default `false`) to `StoryBeat`.
3. Creating index `IX_StoryBeat_Shift_Player` on `("ShiftId", "PlayerId")`.
4. Updating PostgreSQL check constraint `CHK_Beat_SequenceOrder` if sparse ordering is adopted.

---

## 11. Research Approach Integration

### 11.1 Mapping Research Components to Concrete Implementation

| Literature Review Component (Hybrid Approach 1) | Research Paper Reference | Concrete LoopGame Runtime Implementation | Classification |
| :--- | :--- | :--- | :--- |
| **1. Constrained Generation** | SINE [16], Detective Duck [13], Reverie [15] | Pydantic JSON schema decoding + Jinja2 character persona prompt templates in FastAPI. | **Core Research Requirement** |
| **2. Automated Structural Checks** | SINE [16] | Pydantic validation of data types, string bounds, and enum invariants. | **Core Research Requirement** |
| **3. Playability & Invariant Checks** | Storylet Authoring [14], SINE [16] | .NET `DeterministicNarrativeValidator` enforcing choice contiguity, desktop events, and sequence constraints. | **Core Research Requirement** |
| **4. Autonomous Fixer Agent** | SINE [16] | FastAPI `/repair` endpoint consuming .NET diagnostics and applying surgical patches. | **Core Research Requirement** |
| **5. Human-in-the-Loop Governance** | Alan Turing [4], Academical 2.0 [10] | **Runtime Engineering Adaptation**: Human-authored curriculum anchors + deterministic static fallbacks + post-hoc audit logging. | **Engineering Adaptation** |

### 11.2 Academic Accuracy Statement
The Literature Review explicitly defines Human Review as a **pre-publication authorization gate** where human educators inspect content before it reaches learners ([4], [10]). In a live player-time runtime environment, blocking generation on human approval creates an unplayable latency bottleneck.

Therefore, this architecture represents an **Engineering Adaptation of Approach 1**:
- Human authority is enforced **a priori** through fixed shift curricula, practice code tasks, and static fallback beats.
- Human governance is maintained **a posteriori** through comprehensive telemetry persisted in `AiGenerationLog`, enabling post-hoc administrative review and iterative prompt refinement.

---

## 12. .NET Backend Implementation Roadmap (.NET Team)

```
┌─────────────────────────────────────────────────────────────┐
│             Roadmap: .NET Backend Tasks                     │
├──────────────┬───────────────────────────────┬──────────────┤
│ Task ID      │ Module / Scope                │ Dependencies │
├──────────────┼───────────────────────────────┼──────────────┤
│ TASK-NET-201 │ Domain & EF Core Migration    │ None         │
│ TASK-NET-202 │ Query Scoping & Isolation     │ 201          │
│ TASK-NET-203 │ Deterministic Validator       │ None         │
│ TASK-NET-204 │ Typed AI Narrative Client     │ None         │
│ TASK-NET-205 │ Runtime Orchestrator          │ 202, 203, 204│
│ TASK-NET-206 │ Hangfire Consequence Job      │ 205          │
│ TASK-NET-207 │ xUnit Unit & Integration Tests│ 201 - 206    │
└──────────────┴───────────────────────────────┴──────────────┘
```

### Task Specifications

#### TASK-NET-201: Domain Entity & Migration
- **Objective**: Add `PlayerId` (`int?`), `IsAiGenerated` (`bool`), and `GenerationLogId` (`int?`) to `StoryBeat.cs`.
- **Files**: `StoryBeat.cs`, `StoryBeatConfiguration.cs`, and new EF Core migration.
- **Acceptance Criteria**: Database migration applies cleanly with index `IX_StoryBeat_Shift_Player`.

#### TASK-NET-202: Player Scoping across Read & Write Paths
- **Objective**: Update queries in `NarrativeService` and `ChoiceService` with player isolation checks.
- **Files**: `NarrativeService.cs#L698`, `NarrativeService.cs#L102`, `ChoiceService.cs#L37`, `ChoiceService.cs#L177`.
- **Acceptance Criteria**: Player B receives 403 Forbidden or not-found when attempting to access Player A's generated beats or choices.

#### TASK-NET-203: Deterministic Narrative Validator
- **Objective**: Implement `DeterministicNarrativeValidator.cs` and unit test suite.
- **Acceptance Criteria**: Detects non-contiguous choices, invalid tiers, malformed desktop events, and non-null consequence sequence orders.

#### TASK-NET-204: Typed HTTP Client & Polly Resilience
- **Objective**: Implement `AiNarrativeHttpClient.cs` consuming FastAPI `/generate` and `/repair`.
- **Acceptance Criteria**: Configured with timeouts, circuit breaker, and RFC 7807 error translation.

#### TASK-NET-205: Narrative Runtime Orchestrator
- **Objective**: Implement `NarrativeRuntimeOrchestrator.cs`.
- **Acceptance Criteria**: Executes generation → validation → repair loop; enforces MVP `IsEvaluateable = false` invariant; triggers static fallback on failure.

#### TASK-NET-206: Hangfire Consequence Background Job
- **Objective**: Implement `GenerateDynamicConsequenceJob.cs` using `IBackgroundJobClient`.
- **Acceptance Criteria**: Enqueued from `ChoiceService.SubmitChoice`; executes 3-tier atomic persistence (`StoryBeat` → `Consequence` → `ConsequenceQueue`).

#### TASK-NET-207: xUnit Test Suite
- **Objective**: Comprehensive unit and integration test coverage in `LoopGame.Tests`.
- **Acceptance Criteria**: Tests for player isolation, validator rules, orchestrator timeout tripping, and fallback persistence pass cleanly.

---

## 13. Integration, Testing, and Benchmarking Plan

### 13.1 Integration Testing Strategy

```
┌─────────────────────────────────────────────────────────────┐
│                    TEST SUITE ARCHITECTURE                  │
├───────────────────────┬─────────────────────────────────────┤
│ Level                 │ Scope & Tools                       │
├───────────────────────┼─────────────────────────────────────┤
│ 1. FastAPI Unit       │ pytest, Pydantic validation, mocks  │
│ 2. .NET Unit          │ xUnit, Moq, FluentAssertions        │
│ 3. Contract Tests     │ WireMock.Net verifying JSON schemas │
│ 4. Integration Tests  │ Testcontainers (PostgreSQL) + API   │
│ 5. End-to-End Tests   │ Choice click -> Hangfire -> Next Day│
│ 6. Resilience Tests   │ Simulated timeouts, provider 429s   │
└───────────────────────┴─────────────────────────────────────┘
```

### 13.2 Benchmarking & SLA Calibration Phase
Before fixing production SLA constants:
1. Execute 250 test generation calls using test player profiles.
2. Measure response latencies across model candidates (OpenAI `gpt-4o-mini`, Azure OpenAI, local `Qwen 2.5 14B`).
3. Compute P50, P90, and P99.
4. Establish the operational synchronous timeout at P95 + 500 ms. If P95 > 4.0 s, convert the scenario to speculative asynchronous pre-generation.

---

## 14. Risks, Trade-offs, and Final Decisions

| Risk / Trade-off | Impact | Likelihood | Mitigation Strategy |
| :--- | :---: | :---: | :--- |
| **LLM Provider Outage / 429 Rate Limit** | High | Medium | Dual-layer mitigation: FastAPI multi-provider failover + .NET circuit breaker routing to pre-scripted static fallback beats. |
| **Hallucinated Game Logic or Broken Code** | High | Low | LLM is restricted to narrative text and roleplay dialogue; mandatory practice tasks and C code tests remain 100% human-authored in `PracticeTask`. |
| **Database Table Growth from Dynamic Beats** | Low | High | Dynamic beats are lightweight (< 2 KB). Configure a scheduled Hangfire cleanup job purging AI beats belonging to deleted/guest accounts older than 30 days. |
| **Concurrent Player Requests Stalling Server** | Medium | Low | Hangfire decouples consequence generation; synchronous in-shift generation utilizes bounded connection pooling and strict HTTP cancellation tokens. |

---

## 15. Final MVP Architecture and Execution Order

### 15.1 MVP Architecture Summary
- **Generation Scope**: Asynchronous dynamic consequence beats (deferred to subsequent shifts) + synchronous in-shift branching beats at designated decision points.
- **Assessment Safety**: All AI choices hardcoded to `IsEvaluateable = false`.
- **Persistence**: Scoped `StoryBeat` (`PlayerId = <id>`) with transactional 3-tier consequence chaining (`StoryBeat` → `Consequence` → `ConsequenceQueue`).
- **Orchestration**: Single-loop coordination in .NET; single-pass targeted repair in FastAPI; execution in Hangfire and ASP.NET Core.

### 15.2 Cross-Team Execution Order

```
Sprint 1: Schema & Contract Freeze
├── AI Team: TASK-AI-101 (Pydantic Schemas) & TASK-AI-102 (Prompts)
└── .NET Team: TASK-NET-201 (Migration) & TASK-NET-203 (Validator)
       │
       ▼
Sprint 2: Service Implementation
├── AI Team: TASK-AI-103 (Generate) & TASK-AI-104 (Repair)
└── .NET Team: TASK-NET-202 (Isolation) & TASK-NET-204 (AI Client)
       │
       ▼
Sprint 3: Orchestration & Background Processing
├── AI Team: TASK-AI-105 (Guardrails & Telemetry)
└── .NET Team: TASK-NET-205 (Orchestrator) & TASK-NET-206 (Hangfire Job)
       │
       ▼
Sprint 4: Integration, Benchmarking & Acceptance
├── Joint: Contract testing via WireMock
├── Joint: Latency benchmarking (P50, P90, P99)
└── Joint: End-to-end player choice & consequence verification
```

### 15.3 Acceptance Criteria for MVP Completion
1. **Zero Assessment Drift**: 100 consecutive player runs with dynamic choices yield identical `ConceptMasterySnapshot` calculation invariants as purely static gameplay.
2. **100% Player Isolation**: Player B cannot view, save, or select choices belonging to Player A's generated beats.
3. **Resilience Invariant**: Disconnecting the FastAPI service results in 100% seamless fallback to static curated beats with zero game crashes or unhandled client errors.
4. **Valid Relational Persistence**: Every generated consequence creates valid rows in `StoryBeat`, `Consequence`, and `ConsequenceQueue` respecting check constraints.
