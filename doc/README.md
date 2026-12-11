# Documentation index

| Document | Audience | Purpose |
| --- | --- | --- |
| [Assignment](tech-lead-ai-driven-development-test-assignment.md) | Everyone | The specification. Highest authority. |
| [Implementation strategy](tech-lead-implementation-strategy.md) | Everyone (reference) | Technology, architecture and testing decisions. Read sections on demand. |
| [Review analysis](tech-lead-test-assignment-review-analysis.md) | Orchestrator, QA (reference) | Hidden correctness scenarios, ambiguities, proposed assumptions, test matrix. Source of the assumptions register. |
| [Roadmap](plan/roadmap.md) | Orchestrator | Phases, stories, dependencies, parallel lanes, gates, time budget, prerequisites. |
| [Stage 1 briefs](plan/stage-1-briefs.md) | Orchestrator, DevOps, backlog agent | Ready-to-run briefs for the setup stage: scaffold/CI/GitHub configuration and backlog/GitHub Project. |
| [Assumptions register](assumptions.md) | Human lead, orchestrator, QA, developers | Draft A01-A30, rationale, sources and planned verification; empty D01+ decision log. Human G0 approval required before Phase 1. |
| [AI work log](ai-work-log.md) | Orchestrator, human lead, reviewer | Factual stories, gates, metrics and recovery incident; unknown timings and monitoring limitations are explicit. |
| [Team handbook](team/handbook.md) | Every agent | Architecture brief, conventions, workflow, code review, conflicts, CI/CD, testing. |
| [Agentic practices](team/agentic-practices.md) | Orchestrator, human lead | Team composition, models, agent setup, skills, context economy, estimation, metrics, quality control, recovery. |
| Role guides: [Orchestrator](team/roles/orchestrator.md) · [Developer](team/roles/developer.md) · [DevOps](team/roles/devops.md) · [QA](team/roles/qa.md) | One role each | Role-specific responsibilities, workflow and checklists. |

The assumptions register remains **draft until explicit human G0 approval**; document merge alone does not authorize Phase 1. The strategy's `docs/` folder refers to this `doc/` folder.

**Reading order for a new agent:** `AGENTS.md` (repository root) → own role guide → the assigned issue → only the documents/sections the issue links to.
