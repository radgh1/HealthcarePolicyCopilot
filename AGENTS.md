# AGENTS

## Purpose

Healthcare Policy Copilot is a HIPAA-aligned architecture MVP for grounded policy Q&A and human-reviewed recommendations.

## Guardrails

- The system may draft recommendations but must not make final care approvals or denials.
- Any consequential outcome requires explicit human review and reviewer identity capture.
- Use de-identified synthetic data only for local development and evaluation.
- Never store secrets in source code.

## Roles

- User: Submits policy documents and policy questions.
- Reviewer: Approves or rejects recommendations with comments.
- Administrator: Maintains policy corpus and environment configuration.

## Local Development Mode

- Local MVP uses deterministic in-memory/fake adapters for storage, search, language model, and messaging.
- Azure-facing components are behind interfaces and can be swapped with production adapters later.
