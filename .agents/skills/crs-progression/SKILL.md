---
name: crs-progression
description: Design, implement or review CRS tutorial choices, campaign missions, daily seeds, local bests and repeatable reward rules.
---

# CRS Progression

Start with the [roadmap](../../../docs/WEB_ROADMAP.md) and [current scoring](../../../docs/gameplay/score-balance.md). Check which modes the launcher actually exposes.

- For a lesson, identify the single decision and the observation that explains it. Trace `DemoTutorialView.ts` on seed 1001. Try the M21/M22 comparison and explain the observed tradeoff in plain language. Use the actual score breakdown. Keep full engineering readings available.
- For a mission, specify starting seed, compatible profile, cadence, allowed actions, completion, failure, retry and how the player learns the result. Test waiting and repeating the same move before accepting a target. Tune thresholds from replayed runs.
- Keep authoritative objectives and award decisions in ReactorSim.Game. Extend the versioned Browser contract only when existing observations are insufficient. Keep local presentation preferences and verified results separate from reactor state. Preserve sandbox provenance and older checkpoints.
- For stored progress, define a stable challenge identity including rules version. Check retry, restore, duplicate delivery, a changed seed and an incompatible profile. For a daily challenge define the date boundary explicitly and test across midnight.
- Verify shared changes with the Release .NET and browser checks. For lesson changes run the tutorial smoke and observe whether a new player can explain their next choice.
