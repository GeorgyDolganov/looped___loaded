# Specification Quality Checklist: Оружие spike

**Purpose**: Validate specification completeness and quality before proceeding to planning
**Created**: 2026-12-08
**Feature**: [spec.md](../spec.md)

## Content Quality

- [x] No implementation details (languages, frameworks, APIs)
- [x] Focused on user value and business needs
- [x] Written for non-technical stakeholders
- [x] All mandatory sections completed

## Requirement Completeness

- [x] No [NEEDS CLARIFICATION] markers remain
- [x] Requirements are testable and unambiguous
- [x] Success criteria are measurable
- [x] Success criteria are technology-agnostic (no implementation details)
- [x] All acceptance scenarios are defined
- [x] Edge cases are identified
- [x] Scope is clearly bounded
- [x] Dependencies and assumptions identified

## Feature Readiness

- [x] All functional requirements have clear acceptance criteria
- [x] User scenarios cover primary flows
- [x] Feature meets measurable outcomes defined in Success Criteria
- [x] No implementation details leak into specification

## Notes

- Validation iteration 1: the first draft said every multi-spike shot returns one round. That contradicted drum, whose queue already spends and returns a round on each step. FR-008, FR-014, user story 3 and SC-004 now keep one return for a buck volley and one return per drum step.
- Validation iteration 1 also left bare-spike damage able to be read as a full hit on every buck spike. FR-004 now applies the full hit only to a single spike without buck. FR-007 shares that hit across the buck group the same way buck already shares a shot. FR-010 and FR-011 keep each mine and each electrify sequence whole.
- Validation iteration 2: all items pass.
- No [NEEDS CLARIFICATION] markers. Open choices are recorded as defaults in `spec.md` Assumptions.
- 2026-12-08 correction: an epic spike has no timer of its own, but every spike disappears when the round ends. A round change does not leave spikes behind and does not detonate them. A sequence still running at the round end is cut off.
- 2026-12-08 flight correction: the delivery uses the same speed, flight time, walls, bounces and ghost as a normal bullet. A click behind a wall without ghost still spends the shot, the projectile ricochets, and the cube appears where that flight ends. The round stays off the ring until the cube is gone. The projectile still does not wound or explode on the way. Re-checked: all checklist items pass, no clarification markers.
- 2026-12-09 break correction: stepping deals the effect once and does not remove the spike. The spike disappears on its own timer, or at lap end if it has none. A timer that expires mid-sequence cuts the remaining ticks and mine. The round returns when the spike is gone, not when the enemy steps. Re-checked: all checklist items pass, no clarification markers.
- 2026-12-09 one-shot correction: a lying warhead spike explodes once for its whole life, and electrify starts one tick sequence, even if several enemies step on it. Later steps do not start another blast or another tick run. Re-checked: all checklist items pass, no clarification markers.
- 2026-12-09 contact correction: every enemy who steps on a lying spike takes one ordinary hit, and the spike stays until its timer. Warhead still fires once per life, including the extra blasts of an item that already adds them, and later steps keep dealing the ordinary hit. Electrify no longer ticks the enemy who stepped; a line between every pair of lying spikes deals one electrify tick on a crossing and stops at a wall unless ghost is owned. A delivery plants only when it hit no enemy; an enemy hit in flight takes an ordinary shot and leaves no cube. Re-checked: all checklist items pass, no clarification markers.
- Defaults worth a look before planning: a buck group splits only the ordinary step hit, and each new step on that spike deals that share again; each spike still carries a full warhead blast, and a line tick is a full electrify tick; drum and electrify stay mutually exclusive; a spike and its line do not break a path obstacle; a spike that times out does not explode.
- Items marked incomplete require spec updates before `/speckit-clarify` or `/speckit-plan`
