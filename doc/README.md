# Documentation index

| Document | Audience | Purpose |
| --- | --- | --- |
| [Assignment](tech-lead-ai-driven-development-test-assignment.md) | Everyone | The specification. Highest authority. |
| [Implementation strategy](tech-lead-implementation-strategy.md) | Everyone (reference) | Technology, architecture and testing decisions. Read sections on demand. |
| [Review analysis](tech-lead-test-assignment-review-analysis.md) | Orchestrator, QA (reference) | Hidden correctness scenarios, ambiguities, proposed assumptions, test matrix. Source of the assumptions register. |
| [Roadmap](plan/roadmap.md) | Orchestrator | Phases, stories, dependencies, parallel lanes, gates, time budget, prerequisites. |
| [Stage 1 briefs](plan/stage-1-briefs.md) | Orchestrator, DevOps, backlog agent | Ready-to-run briefs for the setup stage: scaffold/CI/GitHub configuration and backlog/GitHub Project. |
| [Assumptions register](assumptions.md) | Human lead, orchestrator, QA, developers | A01-A30, rationale, sources and planned verification; D01 records the human's 2026-12-11 approval. G0 must pass before Phase 1. |
| [AI work log](ai-work-log.md) | Orchestrator, human lead, reviewer | Factual stories, gates, metrics and recovery incident; unknown timings and monitoring limitations are explicit. |
| [Team handbook](team/handbook.md) | Every agent | Architecture brief, conventions, workflow, code review, conflicts, CI/CD, testing. |
| [Agentic practices](team/agentic-practices.md) | Orchestrator, human lead | Team composition, models, agent setup, skills, context economy, estimation, metrics, quality control, recovery. |
| Role guides: [Orchestrator](team/roles/orchestrator.md) · [Developer](team/roles/developer.md) · [DevOps](team/roles/devops.md) · [QA](team/roles/qa.md) | One role each | Role-specific responsibilities, workflow and checklists. |

The human approved the assumptions register's policies on 2026-12-11 (D01); **G0 is not passed** until S0-1 is merged with a building solution and final reviews complete. Document merge alone does not authorize Phase 1. The strategy's `docs/` folder refers to this `doc/` folder.

**Reading order for a new agent:** `AGENTS.md` (repository root) → own role guide → the assigned issue → only the documents/sections the issue links to.
