# SHIFT (LoopGame) — Backend Feature & API Inventory Report

> **الغرض من المستند:** هذا تقرير شامل لكل الـ Features والـ Endpoints الموجودة فعليًا في الـ Backend (ASP.NET Core / Clean Architecture) الخاص بمشروع **SHIFT (LoopGame)**. الهدف إن AI تاني (أو مراجع) يقرأ المستند ده، يقارنه بـ Repo الـ Frontend، ويحدد:
> 
> - أي Feature في الباك مفيش Screen/Component ليها في الفرونت.
> - أي Endpoint متنفذ في الباك ومش متستخدم (مش متكول) من الفرونت.
> - أي Feature متوقعة حسب الـ SRS لكنها لسه مش موجودة أصلاً في الباك (هتتحدد في قسم "Known Gaps" في الآخر).

> **ملاحظة مهمة:** الريبورت ده مبني على فحص الكود الفعلي (Controllers / Services / DTOs) مش على التصميم النظري بس. فين ما كان فيه فرق بين التصميم (SRS/Docs) والكود الفعلي، تمت الإشارة لذلك.

---

## 0. Technology Stack & Architecture Snapshot

- **Framework:** ASP.NET Core 9 (Web API), Clean Architecture (Domain / Application / Infrastructure / API)
- **Database:** PostgreSQL + EF Core 9 (migrations موجودة)
- **Auth:** ASP.NET Identity + JWT Bearer (Access Token 15 min + Refresh Token 7 days, SHA-256 hashed)
- **Background Jobs:** Hangfire (PostgreSQL storage) — Assessment events, Mastery computation, AI Side Task generation
- **File Storage:** AWS S3-compatible (Supabase S3) — لرفع ملفات الشرح (Sheets) اللي بيتولد منها Side Tasks
- **Code Execution:** Microservice منفصل اسمه **CodeRunner** (Docker sandbox) بيشغل كود C ويرجع نتائج الـ Test Cases
- **AI Integration:** External AI service (HTTP Client) لتوليد Side Tasks ديناميكيًا حسب نقاط ضعف الطالب
- **Enum Serialization:** كل الـ enums بترجع كـ **string names** مش أرقام (`JsonStringEnumConverter`)
- **Error Shape الموحد لكل الـ Endpoints:**

  ```json
  { "code": "Domain.ErrorName", "description": "...human readable..." }
  ```

  (ماعدا بعض الحالات زي `EndShift` اللي بترجع `BadRequest(result.Error)` دايمًا بغض النظر عن نوع الخطأ)

### Roles الموجودة في النظام

`player` | `admin` | `super_admin`

### ملاحظة أمان مهمة (لازم الـ Frontend يعرفها)

في أغلب الـ Controllers الخاصة بالـ Player (Narrative, Practice)، الـ `playerId` بييجي كـ **Route Parameter** مش من JWT Claims. يعني الباك مفيش فيه IDOR protection حقيقية على المسارات دي حاليًا (TODO معروف في الكود). الـ Frontend المفروض يبعت الـ `playerId` الصح المرتبط بالـ Session.

---

## 1. Authentication Module (`/api/auth`)

| # | Method | Route | Auth | Body | Response | الوصف |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | POST | `/api/auth/register` | Anonymous | `RegisterDto` (userName, name, email, password, confirmPassword) | `UserToReturnDto` (201) | تسجيل لاعب جديد — بينشئ `ApplicationUser` + `Player` + `PlayerEconomy` (balance=0) تلقائيًا |
| 2 | POST | `/api/auth/login` | Anonymous | `LoginDto` (userName, password) | `UserToReturnDto` | تسجيل دخول — يرجع accessToken + refreshToken + role |
| 3 | POST | `/api/auth/forgot-password` | Anonymous | `ForgotPasswordRequest` (email) | رسالة عامة (لا يفصح هل الإيميل موجود) | يبعت OTP (6 أرقام) عبر الإيميل، صالح 5 دقايق |
| 4 | POST | `/api/auth/reset-password` | Anonymous | `ResetPasswordRequest` (email, code, newPassword) | رسالة نجاح | يتحقق من الـ OTP (Max 5 محاولات) ويغيّر الباسورد |
| 5 | POST | `/api/auth/create-admin` | `super_admin` | `RegisterDto` | `AdminDto` (201) | إنشاء حساب Admin جديد |
| 6 | POST | `/api/auth/refresh` | Anonymous | `RefreshTokenRequest` (refreshToken) | `UserToReturnDto` | تجديد الـ Access Token عبر الـ Refresh Token (مع Token Rotation) |
| 7 | POST | `/api/auth/logout` | `[Authorize]` | `RefreshTokenRequest?` (اختياري) | 204 No Content | إبطال الـ Refresh Token |

**ملاحظات للفرونت:**

- عند التسجيل، اللاعب يبدأ تلقائيًا كـ Rank = `Intern`، Balance = 0.
- الـ Lockout على الحساب بعد محاولات فاشلة متعددة (ASP.NET Identity default).
- لا يوجد Endpoint لـ "اختيار صورة بروفايل" أو تعديل بيانات حساب (Update Profile) — غير موجود في الباك.

---

## 2. Narrative Module — Player Runtime (`/api/narrative`)

> ملحوظة حرجة: الـ Routes دي **لا تاخد `shiftId`** — دايمًا بتشتغل على `Player.CurrentShiftId`.

| # | Method | Route | Body | Response | الوصف |
| --- | --- | --- | --- | --- | --- |
| 1 | POST | `/api/narrative/{playerId}/shifts/start` | — | `NarrativeFlowDto` | يبدأ/يكمل الشفت الحالي: يدمج الـ Consequence Beats المعلّقة (pending) مع الـ Narrative Beats العادية، بيعمل Resume من آخر نقطة محفوظة (`PlayerSave.BeatId`) |
| 2 | POST | `/api/narrative/{playerId}/shifts/{beatId}/save` | — | `NarrativeFlowDto` | Checkpoint — يحفظ موضع اللاعب الحالي في البيت، ويرجع الـ Beats المتبقية من هنا (بدون دمج Consequences تاني) |
| 3 | POST | `/api/narrative/{playerId}/shifts/end` | — | `{ msg: "End Shift Success!" }` | ينهي الشفت الحالي (لازم `IsGateCleared == true` أولًا)، يتقدم للشفت اللي بعده (`ShiftNumber + 1`)، يصفّر `PlayerSave.BeatId = 1` |
| 4 | GET | `/api/narrative/{playerId}/beats/{beatId}/choices` | — | `ChoiceDto[]` | يرجع كل الاختيارات المتاحة على بيت معين (لازم البيت يكون في الشفت الحالي للاعب) |
| 5 | POST | `/api/narrative/{playerId}/choices/{choiceId}/submit` | — | `ChoiceDto` | تسجيل اختيار اللاعب — بيسجّل `PlayerChoice` (immutable)، لو فيه `ConsequenceId` بيعمل Queue لتنفيذه في شفت مستقبلي، ولو `IsEvaluateable == true` بيزود `GateAttempts` ويبعت Assessment Event (`choice_submission`) |

### Beat Content Structure (`StoryBeatContent`, JSON)

```json
{
  "text": "...",
  "avatar": "string|null",
  "sound_effect": "string|null",
  "choices": [{ "index": 1, "text": "..." }]
}
```

### Desktop Event Structure (`DesktopEvent`, JSON — side effects على سطح مكتب اللعبة LoopOS)

```json
{ "event_type": "...", "app_name": "...", "notification_title": "...", "payload": {} }
```

### Apps المتاحة لعرض الـ Beats (`BeatApp` enum)

`WhatsUpp` | `MailLoop` | `LoopCode` | `System` | `VideoCall` | `Notification`

### Beat Types

`Narrative` (عادي، له `sequenceOrder`) | `Consequence` (مؤجل، بينضاف لاحقًا لشفت مستهدف، له `InjectPosition`: `start`|`end`)

### Choice Tiers (`ChoiceTier`)

`Ideal` (1) | `Acceptable` (2) | `Debt` (3) | `Mistake` (4)

**Features المطلوبة في الفرونت لتغطية الموديول ده:**

- [ ] شاشة عرض الـ Beats بالتتابع مع تأثير الـ delay/typing indicator (`delaySeconds`)
- [ ] محاكاة تطبيقات LoopOS الوهمية: WhatsUpp (شات)، MailLoop (إيميل)، LoopCode (محرر كود عرض فقط)، System Modal، VideoCall، Notification Toast
- [ ] عرض أزرار الاختيارات (حتى 4 اختيارات) مع `immediateFeedback` toast بعد الاختيار
- [ ] معالجة الـ `desktopEvent` (تغيير الخلفية، فتح أيقونة جديدة، إلخ) — لو موجودة في الفرونت
- [ ] زرار/شرط لإنهاء الشفت (`EndShift`) بيظهر بس لما الـ Practice Gate يتقفل (`gateCleared == true`)
- [ ] Auto-save مع كل بيت أو كل فترة

---

## 3. Narrative Module — Admin Content Management (`/api/admin`)

**Auth:** `[Authorize(Roles = "super_admin")]`

### 3.1 Shifts

| # | Method | Route | Body | Response |
| --- | --- | --- | --- | --- |
| 1 | GET | `/api/admin/shifts` | — | `ShiftDto[]` (مرتبة حسب Chapter ثم Shift Number) |
| 2 | GET | `/api/admin/shifts/{shiftId}` | — | `ShiftDetailDto` (يشمل narrativeBeats + consequenceBeats) |
| 3 | POST | `/api/admin/shifts` | `CreateShiftDto` | `ShiftDetailDto` |
| 4 | PUT | `/api/admin/shifts/{shiftId}` | `UpdateShiftDto` (partial update) | `ShiftDetailDto` |
| 5 | DELETE | `/api/admin/shifts/{shiftId}` | — | 204 (محظور لو فيه player progress أو story beats مرتبطة) |

`CreateShiftDto`: `shiftNumber, chapterNumber, title, description, conceptTag, numberOfTasks, isCapstone, unlockCondition`

`ShiftUnlockCondition`: `prerequisiteShiftId, minRank, requiredConcept, minMasteryScore` (JSON — لكن **غير مُفعّل فعليًا** في منطق `StartShift`! الحقل محفوظ بس مش بيتفحص وقت التشغيل)

### 3.2 Story Beats

| # | Method | Route | Body | Response |
| --- | --- | --- | --- | --- |
| 1 | GET | `/api/admin/beats/{beatId}` | — | `BeatDto` |
| 2 | POST | `/api/admin/beats` | `CreateStoryBeatDto` | `BeatDto` — لو Consequence بينشئ `Consequence` row تلقائيًا |
| 3 | PUT | `/api/admin/beats/{beatId}` | `UpdateStoryBeatDto` | `BeatDto` |
| 4 | PUT | `/api/admin/beats/{beatId}/assign-shift/{shiftId}` | — | `BeatDto` (نقل البيت لشفت تاني) |
| 5 | DELETE | `/api/admin/beats/{beatId}` | — | 204 (محظور لو فيه ConsequenceQueue pending) |

### 3.3 Choices

| # | Method | Route | Body | Response |
| --- | --- | --- | --- | --- |
| 1 | POST | `/api/admin/choices` | `CreateChoiceDto[]` (batch, max 4 لكل بيت) | `ChoiceDto[]` |
| 2 | PUT | `/api/admin/choices/{choiceId}` | `UpdateChoiceDto` | `ChoiceDto` |

**ما يحتاجه الفرونت:** واجهة Admin/CMS كاملة لإدارة القصة: شجرة Shifts → Beats → Choices، تحرير الـ JSON للـ Content، محرر للـ Consequences والـ Unlock Conditions.

---

## 4. Practice (Code Gate) Module

### 4.1 Player — `/api/practice`

| # | Method | Route | Body | Response | الوصف |
| --- | --- | --- | --- | --- | --- |
| 1 | GET | `/api/practice/{playerId}/task/{shiftId}` | — | `PracticeDto` | يرجع "المهمة التالية" في الشفت بناءً على آخر مهمة مكتملة (Test Cases المخفية مش بترجع) |
| 2 | POST | `/api/practice/{playerId}/submit` | `CodeSubmitRequestDto` (taskId, submittedCode, timeSpentSec, hintUsed) | `CodeSubmitResponseDto` | تشغيل الكود عبر CodeRunner، حساب الـ Tier، تسجيل Attempt، تحديث الـ Gate، منح EGP Bonus |

**Gate Clearance Rule:** الجيت يتقفل (`IsGateCleared = true`) لما عدد المهام المكتملة بنجاح (Ideal/Acceptable) == `Shift.NumberOfTasks`. عند القفل: Status = Completed + دفع الراتب (`PayShiftSalaryAsync`) + Mastery computation job.

**Tier Calculation الفعلي:**

| Pass Rate | Tier |
| --- | --- |
| 100% | `Ideal` |
| جزء منها | `Debt` |
| صفر | `Mistake` |
| (`Acceptable` غير مُفعّل فعليًا في Practice — نقطة توسع مستقبلية فقط) |  |

`CodeSubmitResponseDto`: `tier, testResults (JSON string!), gateCleared, egpEarned (غير مُعبّأ فعليًا = 0 دايمًا), newBalance (null دايمًا), struggleDetected (true لو attempts > 4), maxAttemptsReached (false دايمًا حتى لو الفشل بسبب max attempts)`

> ⚠️ **مهم للفرونت:** `testResults` راجع كـ JSON string مش Array مباشر — لازم `JSON.parse()` عليه.

### 4.2 Admin — `/api/admin/practice`

| # | Method | Route | Body | Response |
| --- | --- | --- | --- | --- |
| 1 | GET | `/api/admin/practice/tasks` | — | `PracticeDto[]` (كل المهام) |
| 2 | POST | `/api/admin/practice/tasks` | `CreatePracticeDto` | `PracticeDto` |
| 3 | PUT | `/api/admin/practice/tasks/{taskId}` | `UpdatePracticeDto` | `PracticeDto` |
| 4 | POST | `/api/admin/practice/testcases` | `TestCaseDto[]` (batch) | `TestCaseDto[]` |
| 5 | PUT | `/api/admin/practice/testcases/{testId}` | `TestCaseDto` | `TestCaseDto` |

**Difficulty Levels:** `SpacedRetrieval` | `Standard` | `Challenge`

**ما يحتاجه الفرونت (Player side):**

- [ ] LoopCode IDE (Type Mode + Assemble/Drag-and-drop Mode المذكور في الـ SRS)
- [ ] عرض الـ Starter Code، الوصف، الـ Test Cases الظاهرة فقط
- [ ] زرار Submit + Loading State أثناء انتظار CodeRunner
- [ ] عرض نتائج الـ Test Cases (Pass/Fail لكل حالة) + Tier Badge
- [ ] عداد المحاولات (`MaxAttempts`) + رسالة "تم الوصول للحد الأقصى"
- [ ] طلب Hint (مربوط بموديول Sahm، شوف قسم 6)
- [ ] مؤشر "Struggle Detected" (لو ظاهر في الـ UX المطلوب)

**ما يحتاجه الفرونت (Admin side):**

- [ ] شاشة لإدارة بنك الأسئلة (Practice Tasks) وربطها بالـ Shifts
- [ ] محرر Test Cases (Visible/Hidden toggle)

---

## 5. Side Task Module (AI-Generated Tasks) — `/api/sidetask`

**Auth:** `[Authorize(Roles = "player")]` (الـ Assign endpoint مقفول بـ Admin)

| # | Method | Route | Body | Response | الوصف |
| --- | --- | --- | --- | --- | --- |
| 1 | GET | `/api/sidetask/{playerId}/active` | — | `SideTaskDto` | المهمة الجانبية النشطة الحالية (أو 404 لو مفيش) |
| 2 | POST | `/api/sidetask/{playerId}/submit` | `SideTaskSubmitRequestDto` (sideTaskId, submittedCode, timeSpentSec, sahmHintsUsed) | `CodeSubmitResponseDto` | تقييم وتسليم الحل، حساب EGP حسب نسبة النجاح، تفعيل أقرب مهمة في الطابور |
| 3 | POST | `/api/sidetask/{playerId}/{sideTaskId}/abandon` | — | `AbandonResultDto` | التخلي عن المهمة + غرامة -100 EGP + تفعيل المهمة التالية |
| 4 | POST | `/api/sidetask/{playerId}/assign` | — | 200 (بدون body) | (Admin only) تعيين مهمة جديدة يدويًا |
| 5 | GET | `/api/sidetask/{playerId}/{sideTaskId}/hints` | — | `SideTaskHintDto[]` | كل التلميحات (المقفولة بترجع `hintText: null`) |
| 6 | POST | `/api/sidetask/{playerId}/hints/unlock` | `UnlockHintRequestDto` (sideTaskId, hintLevel) | `UnlockHintResultDto` | فتح تلميح بمقابل EGP (لو التكلفة > 0) |

### EGP Reward Multiplier حسب الـ Tier (SideTask فقط — مختلف عن Practice):

| Tier | Multiplier |
| --- | --- |
| Ideal | 100% |
| Acceptable | 75% |
| Debt | 25% |
| Mistake | 0% |

### Hint Levels (`HintLevel`)

1 = `ConceptualNudge` (مجاني غالبًا) | 2 = `StructuralGuidance` | 3 = `CodeSnippet`

### توليد المهام بالـ AI (Background — مفيش Endpoint مباشر للفرونت):

بعد `assessment_completed` event → Hangfire Job → يجيب أضعف Concepts → يحمّل ملف الشرح (Sheet) من S3 → يستدعي الـ AI Service → يولّد مهام مرتبة بالصعوبة → أول مهمة Active والباقي Queued.

**ما يحتاجه الفرونت:**

- [ ] شاشة عرض المهمة الجانبية النشطة (عنوان، وصف، EGP Reward، الـ Concept)
- [ ] IDE لتسليم كود المهمة الجانبية
- [ ] زرار Abandon مع Confirmation Dialog (تحذير من الغرامة -100 EGP)
- [ ] قائمة التلميحات (Locked/Unlocked state) + زرار فتح تلميح بمقابل EGP + Confirmation
- [ ] Badge/Notification لما توصل مهمة جانبية جديدة

---

## 6. Economy & Virtual Shop

### 6.1 Economy — `/api/economy`

**Auth:** `[Authorize]` + IDOR check فعلي هنا (Player يشوف حسابه بس، أو Admin)

| # | Method | Route | Role | Body | Response |
| --- | --- | --- | --- | --- | --- |
| 1 | GET | `/api/economy/{playerId}/balance` | Owner/Admin | — | `BalanceDto` (balance, totalEarned, totalSpent, salaryTier) |
| 2 | GET | `/api/economy/{playerId}/transactions?page=&pageSize=` | Owner/Admin | — | `PagedResult<TransactionDto>` |
| 3 | POST | `/api/economy/{playerId}/delta` | `Admin` | `ApplyEgpDeltaRequest` (delta, transactionType, description, referenceId) | `decimal` — تعديل رصيد يدوي |
| 4 | POST | `/api/economy/{playerId}/salary/{shiftId}` | Owner | — | `decimal` (New Balance) — دفع راتب الشفت يدويًا |

**Transaction Types:** `Salary | Bonus | SideTask | Purchase | Penalty | BugBounty`

### 6.2 Shop — `/api/shop`

**Auth:** `[Authorize]` + IDOR check

| # | Method | Route | Body | Response |
| --- | --- | --- | --- | --- |
| 1 | GET | `/api/shop/{playerId}/catalog` | — | `ShopItemDto[]` (مع `isOwned` flag) |
| 2 | GET | `/api/shop/{playerId}/inventory` | — | `InventoryItemDto[]` |
| 3 | POST | `/api/shop/{playerId}/purchase/{itemId}` | — | `PurchaseResultDto` |

**Shop Categories:** `sahm_tier | camera | desk_item | workspace`

**Guard order عند الشراء:** Item available → Rank met → Balance sufficient → Not already owned → (لو Sahm tier) ترتيب الترقية صحيح (one-way upgrade فقط)

**ما يحتاجه الفرونت:**

- [ ] شاشة رصيد EGP + تاريخ المعاملات (Pagination)
- [ ] متجر افتراضي (Shop) بفئات مختلفة + فلترة حسب Rank/الملكية
- [ ] شاشة الـ Inventory (العناصر المملوكة)
- [ ] تطبيق العناصر المشتراة فعليًا على LoopOS (خلفيات، كاميرات، ديكور المكتب)
- [ ] شراء/ترقية اشتراك Sahm من المتجر

---

## 7. Sahm AI Assistant — `/api/sahm`

**Auth:** `[Authorize]` + IDOR check

| # | Method | Route | Body | Response |
| --- | --- | --- | --- | --- |
| 1 | GET | `/api/sahm/{playerId}/status` | — | `SahmStatusDto` (tier, dailyHintLimit, hintsUsedToday, hintsRemaining, resetsAtUtc) |
| 2 | POST | `/api/sahm/{playerId}/hint` | `HintRequestDto` (taskId, taskType, conceptTag, errorMessage, currentCode) | `HintResponseDto` (tier, hintLevel, hintsUsedToday, hintsRemaining, resetsAtUtc, **hintText: null** حاليًا) |

> ⚠️ ملاحظة: `HintResponseDto.HintText` دايمًا `null` في الكود الحالي — توليد نص التلميح الفعلي من AI Orchestration Service **لسه مش متكامل** مع هذا الـ Endpoint (TODO معروف في الكود). الفرونت ممكن يعتمد عليه حاليًا بس للـ counters مش للمحتوى الفعلي.

### Sahm Tiers & Daily Hint Limits (`HintLimits`)

| Tier | Daily Limit |
| --- | --- |
| Free | 3 |
| Pro | 10 |
| Team | 25 |
| Enterprise | Unlimited (255 sentinel في الداتابيز) |

**ما يحتاجه الفرونت:**

- [ ] واجهة شات/مساعد Sahm (زي Chat Widget) تظهر في LoopCode
- [ ] عداد التلميحات المتبقية اليوم + Countdown للـ Reset
- [ ] Dialog للترقية لما يوصل للحد اليومي (يوجّه للمتجر)
- [ ] Badge يوضح الـ Tier الحالي (Free/Pro/Team/Enterprise)

---

## 8. Assessment Module (Stealth) — `/api/assessment`

**Auth:** لا يوجد `[Authorize]` حاليًا (read-only, بس نقطة أمان مفتوحة لازم الانتباه ليها)

| # | Method | Route | Response |
| --- | --- | --- | --- |
| 1 | GET | `/api/assessment/player/{playerId}/mastery` | `ConceptMasterySnapshotDto[]` — كل الـ concepts |
| 2 | GET | `/api/assessment/player/{playerId}/weakest-concepts?topN=3` | `ConceptMasterySnapshotDto[]` — أضعف Concepts |

**مهم:** هذا الموديول **للقراءة فقط**. اللاعب (أو الفرونت) **لا يرسل** Assessment Events مباشرة أبدًا — كل الأحداث بتتسجل داخليًا (Server-side) من Choice/Practice/Sahm Services عبر Hangfire.

**Event Types المسجّلة داخليًا:** `choice_submission | practice_attempt | hint_request | side_task_submission | desktop_interaction | consequence_trigger | gate_cleared | shift_completed`

**Concepts (10):** `Basics, Variables, Conditionals, Loops, Functions, Arrays, Pointers, Strings, Structures, FileIO`

**ما يحتاجه الفرونت:**

- [ ] (اختياري) Dashboard شخصي لعرض الـ Mastery لكل Concept (Progress bars)
- [ ] (اختياري) عرض "نقاط الضعف" للاعب كجزء من الشخصنة

---

## 9. Admin Panel — General (`/api/admin`)

**Auth:** `[Authorize(Roles = "admin")]`

| # | Method | Route | Body | Response | الوصف |
| --- | --- | --- | --- | --- | --- |
| 1 | POST | `/api/admin/sheets/upload` (multipart/form-data) | `file` (.docx/.pdf), `concept` | 202 Accepted | رفع ملف شرح/أسئلة لمفهوم معين (يتخزن في S3 كـ Pending) |
| 2 | GET | `/api/admin/sheets/list/{concept}` | — | `SheetFileDto[]` | قائمة الملفات المرفوعة لمفهوم معين |
| 3 | DELETE | `/api/admin/sheets/delete/{fileId}` | — | رسالة نجاح | حذف ملف مرفوع |
| 4 | GET | `/api/admin/shifts/{shiftId}/students` | — | `PlayerShiftProgressDto[]` | تقدم كل الطلاب في شفت معين |
| 5 | GET | `/api/admin/students/{playerId}` | — | `PlayerOverallProgressDto` | التقدم الكلي للطالب (كل الشفتات، النسبة المئوية، الشفت الحالي) |

**SheetFile Status Lifecycle:** `Pending → Processing → Completed → Failed`

**ما يحتاجه الفرونت (Admin Dashboard):**

- [ ] رفع ملفات شرح/أسئلة لكل Concept + متابعة حالتها
- [ ] Dashboard لمتابعة تقدم الطلاب (فردي وجماعي لكل شفت)
- [ ] (مذكور في الـ SRS لكن **غير موجود فعليًا** في الكود): Class Codes management, Audit Log viewer, AI Generation Logs viewer, Export reports — **راجع قسم Known Gaps**

---

## 10. CodeRunner Microservice (خدمة منفصلة — Internal فقط، الفرونت لا يتعامل معاها مباشرة)

| # | Method | Route | Body | Response |
| --- | --- | --- | --- | --- |
| 1 | POST | `/execute` | `{ language: "c", source_code, test_cases: [{test_case_id, input, expected_output}] }` | `ExecuteCodeResponse { success, status, compile_error, results[] }` |

**Execution Statuses:** `Completed | CompilationError | Timeout | SystemError` **Test Case Statuses:** `Passed | WrongAnswer | RuntimeError | Timeout | MemoryLimitExceeded | OutputLimitExceeded`

> Backend-to-backend فقط — الـ Frontend مش المفروض يكلمها مباشرة، بيكلم `/api/practice/.../submit` أو `/api/sidetask/.../submit` واللي هما بالدور بيكلموا CodeRunner.

---

## 11. Background Jobs (Hangfire — لا يوجد لها Endpoint، لكنها تؤثر على الـ UX)

| Job | المسؤولية | التريجر |
| --- | --- | --- |
| `AssessmentJobs.ComputeMasteryJobAsync` | حساب Mastery Score لكل Concept | بعد Gate Clear |
| `SideTaskGenerationJobs.GenerateSideTasksAsync` | توليد مهام جانبية بالـ AI | بعد `assessment_completed` event |
| Assessment Event Recording | تسجيل الأحداث الخام | بعد كل Choice/Practice/Hint submission |

**تأثير على الفرونت:** الـ Mastery Data والـ Side Tasks الجديدة ممكن **تتأخر** شوية (Eventually Consistent) — الفرونت محتاج يعمل Polling أو Refresh بعد شوية مش يتوقع توفرها فورًا بعد Gate Clear.

---

## 12. Enums Reference الكاملة (لازم تتطابق Strings في الفرونت)

| Enum | Values |
| --- | --- |
| `PlayerRank` | `Intern, Fresh, ExperiencedJunior ("Experienced Junior" في الـ DB), Senior, Lead` |
| `ChoiceTier` | `Ideal, Acceptable, Debt, Mistake` |
| `BeatType` | `Narrative, Consequence` |
| `BeatApp` | `WhatsUpp, MailLoop, LoopCode, System, VideoCall, Notification` |
| `TransactionType` | `Salary, Bonus, SideTask, Purchase, Penalty, BugBounty` |
| `ShiftProgressStatus` | `InProgress, GatePending, Completed` |
| `SideTaskStatus` | `Active, Queued, Submitted, Abandoned, Expired` |
| `SahmTier` | `Free, Pro, Team, Enterprise` |
| `HintLevel` | `ConceptualNudge(1), StructuralGuidance(2), CodeSnippet(3)` |
| `Concept` | `Basics, Variables, Conditionals, Loops, Functions, Arrays, Pointers, Strings, Structures, FileIO` |
| `ConsequenceStatus` | `pending, fired, dismissed` |

---

## 13. ملخص سريع — خريطة كل الـ Features (Checklist شامل للمقارنة مع الفرونت)

### 🔐 Auth

- [ ] Register / Login / Logout
- [ ] Forgot Password / Reset Password (OTP flow)
- [ ] Refresh Token handling (silent refresh)
- [ ] Admin creation (super_admin only)

### 🎮 Narrative / Gameplay

- [ ] Start/Resume Shift + beat rendering
- [ ] Multi-app simulation (WhatsUpp, MailLoop, LoopCode, VideoCall, System, Notification)
- [ ] Choice selection + immediate feedback
- [ ] Consequence injection (تظهر تلقائيًا في شفتات مستقبلية)
- [ ] Save/checkpoint
- [ ] End Shift + progression to next

### 💻 Practice (Code Gate)

- [ ] Fetch next task per shift
- [ ] Code editor (Type mode) — Assemble/drag-drop mode (SRS mentions, verify if implemented)
- [ ] Submit & evaluate code
- [ ] Test results display (parse JSON string!)
- [ ] Attempts counter / max attempts lock
- [ ] Gate clearance → unlock EndShift

### 🧩 Side Tasks

- [ ] Active side task view
- [ ] Submit solution
- [ ] Abandon with penalty confirmation
- [ ] Hints list + unlock flow

### 💰 Economy & Shop

- [ ] Balance display
- [ ] Transaction history (paginated)
- [ ] Shop catalog browsing
- [ ] Purchase flow
- [ ] Inventory view
- [ ] Applied cosmetic items on LoopOS desktop

### 🤖 Sahm AI

- [ ] Hint request UI
- [ ] Daily limit counter + reset countdown
- [ ] Tier upgrade prompt

### 📊 Assessment

- [ ] (Optional) Mastery dashboard
- [ ] (Optional) Weakest concepts display

### 🛠️ Admin Panel

- [ ] Shift/Beat/Choice CMS
- [ ] Practice Task/TestCase CMS
- [ ] Sheet file upload/management (per concept)
- [ ] Student progress dashboard (per shift + overall)

---

## 14. Known Gaps / تناقضات بين التصميم (SRS) والتنفيذ الفعلي

هذه نقاط **موجودة في الـ SRS/التصميم لكنها غير مُنفّذة فعليًا في الباك** — الفرونت **لا يجب** أن يحاول استدعاءها لأنها مش موجودة:

1. **Unlock Condition Enforcement**: `Shift.UnlockCondition` محفوظ في الداتابيز لكن **مش بيتفحص فعليًا** في `StartShift` — أي شفت ممكن يتبدأ بغض النظر عن الشروط.
2. **Class Codes System**: مذكور في SRS (طالب يدخل كود الفصل) لكن **لا يوجد له Controller/Entity فعلي** في الكود الحالي.
3. **Audit Log Viewer / Export Reports / AI Generation Logs Viewer**: الجداول موجودة (`AuditLog`, `AiGenerationLog`) لكن لا يوجد Endpoints مخصصة لعرضها كـ Admin Dashboard.
4. **Sahm Hint Text Generation**: Endpoint موجود لكن بيرجع `hintText: null` دايمًا — التكامل مع الـ AI Orchestration لتوليد نص فعلي **غير مكتمل**.
5. **CodeSubmitResponseDto Economy Fields**: `egpEarned` و `newBalance` في استجابة Practice submit **دايمًا فاضيين** (0 / null) رغم إن الـ EGP فعليًا بيتضاف في الداتابيز — الفرونت محتاج يجيب الـ Balance من `/api/economy/{playerId}/balance` بعد كل submit لو عايز يعرضه.
6. **Acceptable Tier في Practice**: السياسة الحالية لا تنتج Tier = Acceptable أبدًا (بس Ideal/Debt/Mistake) — خاصية مستقبلية.
7. **Admin Authorization على Narrative Endpoints**: الدور المطلوب فعليًا هو `super_admin` not `admin` (رغم إن أماكن تانية بتستخدم `admin`) — تأكد من الدور الصحيح لكل Endpoint.

---

*تم إعداد هذا التقرير من فحص الكود الفعلي لمشروع SHIFT/LoopGame (Controllers, Services, DTOs, Entities) — سبتمبر 2026.*