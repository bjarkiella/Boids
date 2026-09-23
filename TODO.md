## TODO stuff
- Add textures to menu UI
- Add texture to Boid menu UI
- Add sound classes
- Add music classes
- Update the icon to the game window

## Mechanics

Ideas to make the hunt a loop with consequence. Roughly ordered by how much they lean on what exists; each is meant to be an evening-sized chunk.

### Flight feel
- [ ] **Gliding** — hold a key (e.g. Shift) to glide instead of flap. Gliding = no thrust, slow descent, conserves energy. Reuses the sprint particle slot conceptually; needs a glide state on `PlayerEntity`.
- [ ] **Altitude-aware alerting** — the higher the predator is above the flock, the lower the chance/radius the boids get alerted. Needs a height/altitude notion (or reuse vertical distance to flock). Pairs with gliding: a high silent glide becomes the skilled approach.
- [ ] **Gliding shrinks alert radius** — while gliding, boid vision radius against the player is reduced (silent approach). Small change in the player-vs-boid alert path; big feel payoff.

### Predator vitals
- [ ] **Hunger bar** — drains over time; eating refills it; starve and you stall/weaken. Gives the hunt a reason and a clock.
- [ ] **Stamina bar** — sprint/glide actions cost stamina, regen while coasting. Forces flight pacing — can't bull-rush the flock.
- [ ] **Health bar** — lost when boids fight back (see below) or on collisions. The thing the fight-back mechanic threatens.
- [ ] Wire the three bars into the existing UI (reuse `TimerUI`/`BoidCountUI` patterns as `VitalsUI`).

### World
- [ ] **Day/night cycle** — slow tint shift on the parallax background + ambient sound layers. Night shrinks *both* predator and boid vision; changes the rules without new systems. Reuses `BackgroundManager` draw + `SoundManager`.

### Flock fights back
The headline mechanic. Turns the flock into something with will and rewards splitting groups.
- [ ] Track combined flock "life" near the predator (sum of nearby boids' life, or just count).
- [ ] **Threshold engage** — if nearby flock combined life >= predator's, after a 1-2s delay the flock switches to attack mode.
- [ ] **Attack behaviour** — engaged boids chase/ram the predator, dealing damage on contact (drops health).
- [ ] **Disengage** — flock returns to flee mode after a set time, or once the predator is far enough away.
- [ ] **Counter-play** — predator's window: kill/scatter enough boids to drop the combined life below threshold before the engage delay ends. Splitting the group becomes the skill.
- [ ] Tweak constants (threshold ratio, engage delay, attack damage, disengage distance/time) in a constants file.

### Progression & feedback
- [ ] **Run timer** — per-run clock (timer UI already exists; wire it into scoring).
- [ ] **Scoring** — points per catch, bonus for chains/combos, multiplier for catching while in danger (flock is engaged). Reward skilled play.
- [ ] Optional: combo/streak meter for chained catches within a window.

### Suggested evening order
1. Gliding (foundation — several mechanics key off it)
2. Gliding shrinks alert radius + altitude-aware alerting
3. Hunger / Stamina / Health bars + UI
4. Day/night cycle
5. Flock fight-back (biggest chunk; do last when vitals + alerting exist for it to threaten and read against)
6. Timer + scoring (light; good to close on, gives the whole loop a score)
