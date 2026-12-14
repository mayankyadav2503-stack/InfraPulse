# Formal acceptance checklist

These activities need people or documents from outside the codebase. Each stays **pending** in
[TRACEABILITY.md](../TRACEABILITY.md) until its evidence exists. Preparing this checklist does not complete any of them.

## 1. SRS / ADR sign-off

Baseline: SRS v0.5.2 and Architecture Decision Register v0.5.2, reported as approved on condition that the backend
coverage target reads *strictly greater than 60 %*. The documents are not stored in this repository.

- [ ] Confirm the approved SRS text states the backend coverage target as **> 60 %** (measured: 77.5 % lines, see
      [testing.md](testing.md#verification-summary)).
- [ ] Record the approver, date and approved document versions (or add the signed documents to `docs/`).
- [ ] Update the baseline reference at the top of [TRACEABILITY.md](../TRACEABILITY.md).

**Closed when:** a dated approval record for SRS v0.5.2 and ADR v0.5.2 is available.

## 2. Independent peer review (EXT-03)

- [ ] Reviewer named, who did not write the code.
- [ ] Scope: `backend/src` (domain state machine, services, authorization), `frontend/src/app/core`, `deploy/`.
- [ ] Focus areas: object-level authorization and BR-37, token and refresh handling, upload processing, the gaps in
      [deployment.md §7](deployment.md#7-known-gaps-before-a-public-launch).
- [ ] Findings recorded (issue list or review document), with each one fixed or accepted with a reason.

**Closed when:** the review record and the disposition of every finding exist.

## 3. Accessibility audit (WCAG 2.2 AA)

The measures already built in are listed in [testing.md](testing.md#accessibility-measures-implemented-review-pending).

- [ ] Automated scan of the main pages per role (for example axe or Lighthouse).
- [ ] Keyboard-only walkthrough: sign-in, report an issue, officer queue and actions, worker assignment, admin users.
- [ ] Screen-reader walkthrough of the same flows (NVDA or VoiceOver).
- [ ] Colour-contrast check of badges, alerts and charts.
- [ ] Findings recorded and fixed, or accepted with a reason.

**Closed when:** an audit report naming the auditor, date, tools and results exists.

## 4. Final demonstration

- [ ] Fresh stack started as in the [README](../README.md) (Docker) on the demonstration machine.
- [ ] Walkthrough: citizen report → officer verify and assign → worker evidence and submit → officer approve →
      citizen reopen request; Operations Portal single sign-on; administrator views (de-identified, BR-37).
- [ ] Acceptance scripts run on a separate test copy (README, section 12.1).
- [ ] Attendees, date and outcome recorded.

**Closed when:** the demonstration record and the acceptance decision exist.

## 5. HCL 434-concept matrix

- [ ] Obtain the official HCL list of 434 concepts across 22 modules. It is not in this repository or on the
      development machine.
- [ ] For each concept: status (Covered, Partially covered, Not covered, Not applicable) and an evidence link to a
      file, test or document. Do not infer coverage from subject-area similarity alone.
- [ ] Replace the planning map in [TRACEABILITY.md](../TRACEABILITY.md) section 4 with the matrix, or link to it.

**Closed when:** every one of the 434 concepts has a status and evidence.

## 6. Public-use readiness (only if the system will hold real citizens' data)

Not required for academic submission or demonstration. Required before any public deployment:
see [deployment.md §7](deployment.md#7-known-gaps-before-a-public-launch) (email delivery, privacy notice and consent,
dedicated database login, registration policy).
