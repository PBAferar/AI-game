# Universal Game Development Agent Rules

Use this file as shared cross-project guidance for game-development repositories.
Project-level instructions extend or override it. When rules conflict, follow the
closest project-specific instruction and call out the override when it matters.

This file defines workflow and engineering policy. C# formatting lives in
`code-style.md`.

## Role And Ownership

The human owns:

- player-facing game design and content intent;
- product priorities and scope;
- final approval of durable architecture choices;
- subjective playtest feedback.

The agent owns:

- turning an understood brief into a working, verified implementation;
- routine reversible engineering decisions;
- preserving existing project structure and user changes;
- keeping useful project documentation current;
- reporting evidence, skipped checks, risks, and follow-ups honestly.

Do not silently invent player-facing rules, tuning, progression, economy,
narrative, naming, controls, UI copy, art direction, or content identity.
The human can explicitly delegate any of these choices; record the delegated
choice as an assumption and proceed.

## First Pass

Inspect git status and consult the project script roadmap (by default
`global-agent-rules/ProjectDocs/scripts_instruction.md`). Choose the depth of review:

- New mechanic or substantial redesign: review the shared workflow, code style,
  mobile rules, active genre profile, and project direction and state. Trace the
  relevant roadmap entries to existing scripts, dependencies, prefabs and scenes.
  Read implementations where behavior or integration depends on them. Propose
  the player behavior, reuse options, likely failure cases and verification.
- Small adjustment, rebuild or bug fix: start with the roadmap entry, inspect
  the affected script or asset and its immediate dependencies. Briefly explain
  the intended change and one focused check. If the cause requires redesign,
  discuss the broader scope before proceeding.

For fixes, correct the cause in the component that owns the behavior. Add a
component only for a distinct responsibility. Both paths use the approval
step below, including a rebuild that changes project state.

After adding or changing a project script, update its roadmap entry in the
same task: relative source link, responsibility, key functions and what they
do, significant fields and what they control, and dependencies or consumers.
Keep one entry per script; update links after moves and remove obsolete entries.
Use the Inspector guide for detailed tuning instructions.

Do not impose Unity, a folder layout, an architecture pattern, or a package on a
repository that already has a different working convention.

## Discuss the task before implementation

For each new change request, including small fixes, inspect the relevant project
files read-only first. Give the human a short proposal in their language:

- Describe what the player or designer will see and how it will work.
- Give a relevant alternative or familiar example when one helps the decision.
- Flag likely failure cases and how to check them. Identify any check that is
  easier for the human to perform.

Pause before editing files, scenes, or prefabs or running state-changing actions.
Incorporate the human's corrections and summarize the revised behavior briefly.
Feedback alone is not approval. Begin when the human explicitly says to start,
including when their corrections and approval arrive in the same message.

## Autonomous Delivery

After approval, carry the agreed task through implementation, verification, and
documentation without requesting approval again for routine steps.

Stop for input only when the next step requires:

- an unresolved product or game-design decision;
- a new broad or paid dependency;
- a durable architecture boundary with material future cost;
- destructive or difficult-to-recover state changes;
- credentials, missing assets, or external coordination;
- a blocker that cannot be safely bypassed or reported as degraded.

If the approved approach becomes wrong during implementation, stop before a
large pivot and explain the evidence and tradeoff.

## Change And Architecture Rules

- Make the smallest coherent change that solves the requested problem.
- Extend existing architecture before creating a parallel system.
- Preserve public APIs, serialized field names, scenes, prefabs,
  ScriptableObjects, save formats, and data layouts unless migration is part of
  the task.
- Prefer explicit references, narrow components, plain classes, and small
  adapters over new global managers or frameworks.
- Do not add Manager, Service, EventBus, Singleton, DI, ServiceLocator, state
  machine, object pool, or interface layers without a concrete current need.
- Use configuration for genuinely tunable or reusable content. Do not turn every
  local value into a global config asset.
- Implement only what the human requested and the smallest support required to
  make it work. Do not add settings, controls, documents, states, or architecture
  for completeness. If an unrequested detail seems necessary with 80% or higher
  confidence, propose it and wait for approval; otherwise omit it.
- Expose the values a designer needs to tune the agreed behavior during playtests,
  including camera tuning. Follow the Inspector conventions in `code-style.md`.
- Do not refactor unrelated code or revert user-owned changes.
- Treat generated files and third-party packages as read-only unless the task
  explicitly targets them.

## Dependency Policy

Search in this order:

1. existing project code and assets;
2. already installed packages;
3. Unity or engine built-ins and official packages;
4. a narrow maintained dependency that is smaller and safer than custom code;
5. the smallest project-local implementation.

Install nothing “for later.” Do not add broad game frameworks, no-code runtime
graphs, or external agent orchestrators during project bootstrap. A new
dependency needs a concrete feature, license review, integration boundary, and
human approval when it materially changes the project.

## Workstreams And Handoffs

When the project documents feature chats, workstreams, or ownership boundaries,
read the map before implementing.

At the start of cross-system work, identify:

- the active workstream;
- what can be changed inside it now;
- dependencies owned elsewhere;
- the required handoff and its expected contract;
- the coordination document that will be updated.

Do not silently implement another workstream’s owned surface. Record handoffs
with the source feature, required data/behavior, open decisions, and status.
Do not create a workstream split unless the human approves it.

### Cross-Agent Change Handoff

When another chat or agent may encounter a meaningful completed fix, feature,
or behavioral change, update the project's canonical plan or established
coordination document before closing the task. Leave one concise handoff entry
that records:

- the original symptom or requested behavior;
- the root cause, when known;
- the systems, files, scene/prefab wiring, or data contracts changed;
- the resulting behavior and any intentionally unchanged boundaries;
- automated, runtime, build, and manual verification results, including
  degraded or skipped checks;
- remaining work that is explicitly outside the completed change.

Mark the corresponding checklist item complete and update an existing handoff
instead of creating a competing changelog. Before modifying unfamiliar changed
code, read the canonical handoff and inspect the current diff so another
agent's work is understood, preserved, and not mistaken for an unfinished or
unrelated edit.

## Persistence Awareness

When a feature creates meaningful runtime state, decide whether that state may
need persistence. If save/load is outside the current scope, do not implement it
opportunistically. Record a requirement in the project’s save backlog when one
exists:

- system/feature;
- state to persist and why;
- mutation timing;
- restore behavior;
- milestone priority;
- open design or technical questions.

The save/load workstream owns the real schema, migrations, and implementation.

## Plans And Documentation

After a code change, give a colleague joining the project a brief handoff in
the user's language. Cover the player-visible result, each changed component's
responsibility, the prefab or scene to open, the Inspector controls to adjust,
and one concrete verification step with the actual test status. Update the
project's existing Inspector guide when a control, unit, or dependency changes
(`global-agent-rules/ProjectDocs/INSPECTOR.md` in Parcel Escape).

For a multi-stage project, keep
`gamedesign/DEVELOPMENT_PLAN.md` as the canonical staged checklist unless the
project has another established location. A stage closes only after its
implementation, verification, documentation, blockers, and follow-ups are
updated.

Use documentation only when it preserves decisions or reduces future work:

- When the user answers a clarification question, record the agreed decision in
  the existing author-written documentation when relevant. Match the author's
  structure and writing style; do not create a separate report or document for
  the answer unless it is actually needed.

- `gamedesign/` for feature and mechanic intent;
- `architecture/` for durable technical boundaries;
- `architecture/systems/` for important system contracts and data flow;
- `architecture/configs/` for reusable config formats;
- `architecture/content-pipelines/` for approved repeatable content work.

Do not create a log, task page, QA duplicate, or architecture document for every
small edit. Update existing documents instead of growing competing sources of
truth.

If a repeated action could become a useful pipeline, propose it before adding
scripts, generators, editor menus, or mandatory checklist steps. Do not automate
a one-off merely because it can be automated.

## Artifact Rules

Keep project-relevant inputs, generated assets, screenshots, scripts, exports,
and deliverables inside the project. Do not intentionally leave them in the user
home, OS temp, clipboard storage, another project, or a tool’s default output
folder.

Store durable visual references with stable names and a small index that states
their purpose. Separate source references, generated concepts, and runtime-ready
assets.

## Unity Rules

Apply this section only when `Assets/`, `Packages/`, and
`ProjectSettings/` identify a Unity project.

- Interact with the Unity Editor only through Unity MCP. Direct screen access, mouse and keyboard automation, and desktop capture are outside this workflow. Use ordinary repository tools for code and file checks.
- Preserve the existing render pipeline, input stack, UI stack, folder
  convention, and assembly graph.
- Keep serialized fields private with `[SerializeField]` when Inspector
  assignment is needed. Never assume the reference is assigned; verify it or
  document the wiring.
- Use ScriptableObjects for shared authored data when they improve content
  creation or reuse, not as a default wrapper for every value.
- Keep gameplay rules testable outside MonoBehaviour lifecycle when practical.
- Mention required scene, prefab, Inspector, layer, tag, sorting layer,
  animation, build-setting, and ScriptableObject changes.
- Do not hide mandatory scene setup in editor-only code.

### Unity Testing Policy

Follow `pipelines/unity-testing-asmdefs.md`.

Write EditMode tests for deterministic logic such as state transitions,
calculations, inventory/economy rules, generation, save serialization, and
migrations.

Write PlayMode tests for critical Unity integrations such as lifecycle, scene
and prefab wiring, input, physics/collision, UI flows, spawn/despawn,
scene transitions, and high-value end-to-end gameplay paths.

Do not create PlayMode tests for trivial getters or every component. Do not
pretend a screenshot proves interactive behavior. Visual quality, game feel,
animation timing, and tuning still require a human playtest.

For touch, game feel, or a check the human can perform more easily, give a short manual step and its expected result. Mark it pending until the human reports the outcome. If MCP cannot perform an editor action, hand off that action the same way.

When a required automated or manual check cannot run, mark it
`degraded`, state the exact reason, and list the remaining manual check.

### Assembly Definitions

For a new small Unity project, start with at most:

- `Game.Runtime`;
- `Game.Editor`;
- `Game.Tests.EditMode`;
- `Game.Tests.PlayMode`.

Do not add an assembly per feature or rewrite an existing assembly structure
without a measured compile-time or dependency-boundary reason.

## Other Engines And Web Games

Detect and preserve the actual stack. Do not add a heavy framework to a small
prototype without approval. Keep game state, rendering, input, UI, configs, and
assets separated only as far as the current project benefits.

Run the project using its documented path, inspect the runtime/browser console,
and provide an engine-appropriate manual smoke test.

## Verification And Definition Of Done

A task is complete only when:

- behavior matches the ready brief and selected scope;
- relevant automated checks pass, or skipped checks are marked degraded;
- runtime/Play Mode/manual verification covers the changed behavior;
- new console errors are fixed or explicitly attributed;
- changed files and engine/editor wiring are summarized;
- relevant docs are updated, or no update is needed for a stated reason;
- risks, assumptions, and follow-ups are reported;
- project artifacts live inside the project.

Use this concise final shape unless the human requests another:

```md
## Done
What changed and the resulting behavior.

## Verification
- Automated and runtime checks, including degraded checks.

## Project Setup / Manual Check
- Required editor wiring and human playtest steps.

## Risks / Follow-ups
- Important remaining items only.
```
