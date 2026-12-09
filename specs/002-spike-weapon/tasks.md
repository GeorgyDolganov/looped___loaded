---
description: "Task list for the spike weapon"
---

# Tasks: Оружие spike

**Updated**: 2026-12-08 — спецификация после этих задач изменилась. Любой шип летит снарядом к точке клика, снаряд исчезает, потом появляется куб. Патрон выходит на круг, когда куб исчез. Клик без годной точки патрон не тратит. Отмеченные задачи описывают прежнее поведение.

**Input**: Design documents from `/specs/002-spike-weapon/`

**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/spike-behavior.md, quickstart.md

**Tests**: Не запрашивались. Отдельных тестовых задач нет. Сверка чисел рецепта — уже существующая `trinket_parity`. Поведение — прогон quickstart.md в редакторе.

**Organization**: Задачи разложены по пользовательским историям, чтобы каждую можно было сделать и проверить отдельно.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Можно делать параллельно (другие файлы, нет зависимости от незавершённых задач)
- **[Story]**: История, к которой относится задача (US1, US2, US3, US4)
- В каждой задаче указан путь к файлу

## Path Conventions

Игровой код в `Code/`, карта в `Assets/trinkets/`. Новый тип только у ловушки: `Code/Rounds/FloorSpike.cs`. Остальное — правки существующих файлов из plan.md.

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Карта spike и флаг рецепта, без постановки на арену

- [X] T001 [P] Create `Assets/trinkets/spike.trinket` with `data-model.md` `Карта SPIKE.Id`, `data-model.md` `Карта SPIKE.Title`, `data-model.md` `Карта SPIKE.Rarity`, `data-model.md` `Карта SPIKE.MaxLevel`, `data-model.md` `Карта SPIKE.InPool`, `data-model.md` `Карта SPIKE.Flags`, `data-model.md` `Карта SPIKE.Mods`, and `data-model.md` `Карта SPIKE.Requires / Excludes`. Leave the icon on the existing stick fallback from research.md. Do not add stat mods
- [X] T002 [P] Register `spike.trinket` in the pool file set in `Code/Rounds/Trinkets.cs` so the card from T001 is offered outside the editor
- [X] T003 [P] Add `GunFlag.Spike` in `Code/Rounds/TrinketDef.cs` and `data-model.md` `GunRecipe.Spike` on `GunRecipe` in `Code/Rounds/RoundSlot.cs`. Do not change existing flag bits

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Флаг доходит до рецепта, куб умеет появиться и исчезнуть вместе с кругом. Выстрел ещё ставит обычный снаряд

**⚠️ CRITICAL**: Истории не начинать, пока эта фаза не закончена

- [X] T004 [P] In `Code/Rounds/TrinketBuild.cs`, copy the spike flag into `data-model.md` `GunRecipe.Spike`. Do not clear `Beam` and do not change `Auto` when the flag is set
- [X] T005 [P] In `Code/Rounds/TrinketParity.cs`, add `SPIKE` to `Pool`, set the legacy recipe's `data-model.md` `GunRecipe.Spike` from ownership of that card, and compare the flag. Leave every other legacy number unchanged
- [X] T006 [P] In `Code/Rounds/StatSheet.cs`, show a stat-sheet line for the spike flag from T003. Do not retune other flag text
- [X] T007 [P] Create `Code/Rounds/FloorSpike.cs` that can spawn and destroy the placeholder cube, storing `data-model.md` `FloorSpike.Flat`, `data-model.md` `FloorSpike.Side`, `data-model.md` `FloorSpike.Spacing`, `data-model.md` `FloorSpike.Life`, `data-model.md` `FloorSpike.Claimed`, `data-model.md` `FloorSpike.Victim`, `data-model.md` `FloorSpike.TicksLeft`, `data-model.md` `FloorSpike.TickWait`, `data-model.md` `FloorSpike.Mine`, `data-model.md` `FloorSpike.Share`, and `data-model.md` `FloorSpike.Tint`. Spawn uses the plain gray cube from research.md section 2. Destruction does not explode
- [X] T008 Keep `GameLoop.Spikes` in `Code/GameLoop.cs` and destroy every spike from both `OpenLapClear` and `ClearEnemies`, per the Конец круга section of `data-model.md`. Depends on T007

**Checkpoint**: Карта есть в пуле, куб можно создать и он не переживает конец круга. Клик всё ещё выпускает обычный выстрел

---

## Phase 3: User Story 1 - Шип на месте клика (Priority: P1) 🎯 MVP

**Goal**: Без buck, drum, warhead и electrify клик ставит один серый куб на курсор. Враг, наступивший на него, получает один голый удар, и куб исчезает. Пустой шип первой ступени гаснет по своему сроку. Патрон возвращается как после обычного выстрела

**Independent Test**: Выдать `trinket_give SPIKE 1` без других боевых карт. Кликнуть по пустому полу внутри пояса врагов. Один серый куб стоит на курсоре, снаряда нет, патрон уходит на кольцо, пока куб ещё лежит. Враг теряет здоровье одного попадания, куб исчезает. Второй куб без врага пропадает по сроку первой ступени и никого не ранит

### Implementation for User Story 1

- [X] T009 [US1] In `Code/Rounds/FloorSpike.cs`, implement the idle and bare-hit states. Count down `data-model.md` `FloorSpike.Life` only while the fight is not frozen, and skip that countdown when life is negative. The first enemy whose center is within its radius plus half of `data-model.md` `FloorSpike.Side` sets `data-model.md` `FloorSpike.Claimed` and `data-model.md` `FloorSpike.Victim`, including an enemy already standing there on the spawn frame. Deal `data-model.md` `FloorSpike.Share` once, using the same shield, shove, and stun path as a direct projectile hit, then remove the cube. The player does not claim it. Removal by life deals no damage. Depends on T007
- [X] T010 [US1] In `Code/Rounds/RoundInventory.cs`, when `data-model.md` `GunRecipe.Spike` is set, plant one spike at `data-model.md` `Залп постановки.Cursor` instead of `FireVolley` and instead of starting the beam. Spend one magazine round and call `DropSpent` once. Set `data-model.md` `FloorSpike.Flat` and `data-model.md` `FloorSpike.Share` for a single pellet. This task narrows life to stage 1 of the Карта SPIKE lifetime table in `data-model.md`, stored in `data-model.md` `FloorSpike.Life`; later ranks are T012. Skip a point outside the enemy band on `data-model.md` `FloorSpike.Flat`. If nothing is planted, still return the round and use the recipe reload. Depends on T004 and T009
- [X] T011 [P] [US1] In `Code/Player/PlayerAim.cs`, hide the flying-pellet and splash preview while `data-model.md` `GunRecipe.Spike` is set. Keep the cursor reticle. Depends on T004

**Checkpoint**: История 1 проверяется сама. Срок редкой и эпической ступени, ряд buck и мина ещё не обещаны

---

## Phase 4: User Story 2 - Редкие живут дольше, эпические держатся до конца круга (Priority: P2)

**Goal**: Свой срок пустого шипа берётся из ступени карты. Эпический шип внутри круга не гаснет от ожидания. Конец круга снимает шипы любой ступени без урона и без взрыва

**Independent Test**: На редкой ступени тихий шип ещё лежит после срока первой ступени и пропадает по сроку второй. На эпической он лежит дольше обоих сроков, пока круг не кончился. Закончить круг с лежащими шипами: в следующем круге их нет, и от снятия никто не получил урон

### Implementation for User Story 2

- [X] T012 [P] [US2] In `Code/Rounds/RoundInventory.cs`, set `data-model.md` `FloorSpike.Life` from the lifetime table in the Карта SPIKE section of `data-model.md` for the owned level 1, 2, or 3, replacing the stage-1-only narrowing from T010. Depends on T010
- [X] T013 [P] [US2] In `Code/Rounds/FloorSpike.cs`, make the round-end removal used by `Code/GameLoop.cs` drop idle and `data-model.md` `FloorSpike.Claimed` spikes without damage and without a mine, including the Тики → Снят transition in `data-model.md`. Depends on T008 and T009

**Checkpoint**: Истории 1 и 2 работают. Число шипов с одного клика всё ещё одно

---

## Phase 5: User Story 3 - Buck кладёт ряд рядом, drum — очередь в глубину (Priority: P3)

**Goal**: Buck ставит группу рядом с курсором и делит голый удар как дробины. Drum ставит шипы по одному дальше по прицелу, с патроном на каждый шаг. Вместе каждый шаг очереди — боковая группа

**Independent Test**: С первой ступенью buck и без drum один клик ставит боковую группу, патрон возвращается один раз, наступание снимает только задетый куб. С drum и без buck очередь стоит в линию от курсора, по патрону на шаг. С обоими патрон тратится на шаг, а не на каждый куб группы

### Implementation for User Story 3

- [X] T014 [US3] In `Code/Rounds/RoundInventory.cs`, place one volley from `data-model.md` `Залп постановки.Cursor`, `data-model.md` `Залп постановки.Aim`, `data-model.md` `Залп постановки.Step`, and `data-model.md` `Залп постановки.Centers`, using `data-model.md` `FloorSpike.Spacing`. Assign each cube its `data-model.md` `FloorSpike.Share` with `PelletShare` of that volley. One `DropSpent` per volley, not per cube. Depends on T010
- [X] T015 [US3] In `Code/Rounds/RoundInventory.cs`, keep the existing drum burst loop but call the spike plant once per step with `data-model.md` `Залп постановки.Step`, instead of `FireVolley`, so each step returns its own round. Depends on T014

**Checkpoint**: Истории 1–3 проверяются без warhead и electrify

---

## Phase 6: User Story 4 - Мина, молния и молния перед взрывом (Priority: P4)

**Goal**: Warhead превращает шип в мину с полным взрывом этого warhead. Electrify бьёт полными тиками только занявшего врага. Вместе тики кончаются раньше взрыва. Взрыв шипа не ломает преграду. Четыре вида куба отличаются оттенком

**Independent Test**: С одним warhead наступание взрывает как этот warhead, а истечение срока не взрывает. С одним electrify число и пауза тиков совпадают с рецептом, голого удара до них нет. С обоими взрыв идёт после последнего тика и случается даже если цель умерла раньше. В группе buck каждый сработавший шип бьёт полным эффектом. Мина в радиусе преграды преграду не ломает

### Implementation for User Story 4

- [X] T016 [US4] In `Code/Rounds/RoundCombat.cs`, let `Blast` skip `PathBlock` breaks when the caller asks. Existing callers keep breaking blocks
- [X] T017 [US4] In `Code/Rounds/FloorSpike.cs`, run the tick and mine states. `data-model.md` `FloorSpike.TicksLeft` and `data-model.md` `FloorSpike.TickWait` hit only `data-model.md` `FloorSpike.Victim` for the recipe tick damage, not `data-model.md` `FloorSpike.Share`, with the sear bonus on later ticks when the recipe already has it. A dead victim does not take the remaining ticks and does not pass them on, but the waits still finish. `data-model.md` `FloorSpike.Mine` then blasts at `data-model.md` `FloorSpike.Flat` through the T016 path, then repeats for the recipe extra splashes. The T013 round-end removal still skips that mine. Depends on T013 and T016
- [X] T018 [US4] In `Code/Rounds/RoundInventory.cs`, when planting, set `data-model.md` `FloorSpike.Mine`, `data-model.md` `FloorSpike.TicksLeft`, and `data-model.md` `FloorSpike.Tint` from the recipe. No electrify and no warhead keeps the bare US1 hit. A buck group does not split mine or tick damage. Depends on T014 and T017

**Checkpoint**: Все четыре истории проверяются по своим независимым тестам

---

## Phase 7: Polish & Cross-Cutting Concerns

**Purpose**: Не задеть старые карты и пройти игровой прогон

- [X] T019 [P] Confirm `Assets/trinkets/drum.trinket` and `Assets/trinkets/electrify.trinket` still exclude each other, and that `Code/Rounds/TrinketParity.cs` `LegacyBlocked` is unchanged for that pair. Run `trinket_parity` and fix only a `data-model.md` `GunRecipe.Spike` mismatch
- [X] T020 Walk through `specs/002-spike-weapon/quickstart.md` in `Assets/scenes/arena.scene` after T018 and T019

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: Сразу. T001, T002 и T003 параллельны
- **Foundational (Phase 2)**: После Phase 1. Блокирует все истории
- **User Stories (Phase 3+)**: После Phase 2. Дальше по приоритету P1 → P2 → P3 → P4
- **Polish (Phase 7)**: После нужных историй

### User Story Dependencies

- **User Story 1 (P1)**: После Phase 2. От US2, US3 и US4 не зависит
- **User Story 2 (P2)**: После Phase 2 и после посадки из US1. T012 зависит от T010. T013 зависит от T008 и T009 и не зависит от T012
- **User Story 3 (P3)**: После Phase 2 и после одиночной посадки из US1. T014 зависит от T010, T015 от T014. От срока US2 не зависит
- **User Story 4 (P4)**: После Phase 2. T016 можно делать сразу после Phase 2. T017 зависит от T013 и T016. T018 зависит от T014 и T017, потому что мина садится в уже разложенный залп

### Within Each User Story

- Сначала куб и его состояние, потом врезка в выстрел
- Задачи без [P] на одном файле идут по номеру
- История считается готовой на своём checkpoint

### Parallel Opportunities

- T001, T002 и T003 — три разных файла
- T004, T005, T006 и T007 стартуют вместе после Phase 1. T008 ждёт T007
- T011 можно делать вместе с T009 и T010
- T012 и T013 можно делать вместе
- T016 можно делать вместе с US3, он не трогает посадку

---

## Parallel Example: User Story 1

```text
# After Phase 2, different files:
T009  Code/Rounds/FloorSpike.cs     idle timer and bare hit
T011  Code/Player/PlayerAim.cs      hide the flying preview

# Then:
T010  Code/Rounds/RoundInventory.cs  plant one spike and return one round
```

## Parallel Example: User Story 2

```text
T012  Code/Rounds/RoundInventory.cs  life from the owned rank
T013  Code/Rounds/FloorSpike.cs      round end removes spikes without a blast
```

## Parallel Example: User Story 3

```text
# Same file, in order:
T014  Code/Rounds/RoundInventory.cs  buck row and per-spike bare share
T015  Code/Rounds/RoundInventory.cs  drum step plants the next row
```

## Parallel Example: User Story 4

```text
T016  Code/Rounds/RoundCombat.cs     blast can skip path blocks

# Then:
T017  Code/Rounds/FloorSpike.cs      ticks, then mine
T018  Code/Rounds/RoundInventory.cs  arm mine, ticks, and tint at plant time
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Phase 1: карта и флаг
2. Phase 2: рецепт, сверка флага, серый куб, очистка круга
3. Phase 3: один шип на курсоре, удар, срок первой ступени, возврат патрона
4. **STOP and VALIDATE**: независимый тест истории 1
5. Показать клик, серый куб и патрон на кольце

### Incremental Delivery

1. Setup + Foundational → куб существует и умирает вместе с кругом
2. User Story 1 → клик ставит один шип и возвращает патрон
3. User Story 2 → редкий срок, эпический без своего таймера, общий конец круга
4. User Story 3 → ряд buck и очередь drum
5. User Story 4 → мина, тики и порядок «тики, потом взрыв»
6. Каждая история добавляется к уже работающим, не подменяя их

### Parallel Team Strategy

1. Вместе закончить Phase 1 и Phase 2
2. После этого один человек ведёт `Code/Rounds/FloorSpike.cs` (T009 → T013 → T017)
3. Другой ведёт `Code/Rounds/RoundInventory.cs` (T010 → T012 → T014 → T015 → T018), не обгоняя куб, от которого зависит посадка
4. Третий может сразу взять `Code/Player/PlayerAim.cs` (T011) и `Code/Rounds/RoundCombat.cs` (T016)

---

## Notes

- [P] = другой файл и нет зависимости от незавершённой задачи
- Метка истории стоит только на задачах фаз US1–US4
- Поля с ограничениями цитируются как `data-model.md` и `Entity.field`. Числа срока, размера и шага из модели в задачи не скопированы
- Единственное сужение: T010 ставит срок первой ступени, T012 заменяет его строкой купленного уровня
- Автотесты не добавлять: их нет в спецификации. `trinket_parity` — существующая сверка, не новый набор тестов
- Остановиться на checkpoint и проверить историю отдельно

## Phase 8: Convergence

- [X] T021 CRITICAL: In `Code/Rounds/SpikeDelivery.cs` and `Code/Rounds/RoundInventory.cs`, send a straight `SpikeDelivery` to each on-floor point instead of spawning `FloorSpike` on the click frame per FR-001, SC-001, and US1/AC1 (contradicts). The projectile uses ordinary bullet speed, disappears on arrival, and only then creates the cube. It deals no damage and does not explode in flight. Pause does not advance it. Do not use `RoundProjectile`.
- [X] T022 In `Code/Rounds/RoundInventory.cs` and `Code/Rounds/FloorSpike.cs`, call `DropSpent` once per volley or drum step only when the last cube of that shot is gone, per FR-014, SC-004, US1/AC4, and SC-006 (contradicts). Do not return the round on click, on arrival, or while ticks or a mine are still playing. Lap clear and combat clear release any still-held round without a blast.
- [X] T023 In `Code/Rounds/RoundInventory.cs`, when a click, buck volley, or drum step has no on-floor point, leave the magazine, the returned round, and reload untouched per FR-015 and SC-008 (contradicts).
- [X] T024 In `Code/Player/PlayerAim.cs`, draw straight preview segments to the spike placement points while `GunRecipe.Spike` is set, and do not draw bounce or pierce arcs, per plan: PlayerAim preview (contradicts). Keep the cursor reticle.

## Phase 9: Convergence

- [X] T025 In `Code/Rounds/SpikeDelivery.cs` and `Code/Rounds/RoundInventory.cs`, fly each delivery with bullet speed, `recipe.Energy` after `ShotRange.Apply`, `recipe.Bounces`, `recipe.Ghost`, and `recipe.BounceSpeed` per FR-001, US1/AC7, US1/AC8, and US1/AC9 (contradicts). Plant on the aim point only while it is still ahead and reachable. After the first bounce, forget the aim point. A wall with no bounce left plants at the contact. Ghost passes obstacles the same way a bullet does. Plant `FloorSpike` where the flight ends, including off the enemy band, and do not `DropSpent` there. Move only while unfrozen, using `RealTime.Delta`. Do not damage, explode, fetch home, pierce enemies, or break path blocks. Do not use `RoundProjectile`. Mirror panel strikes, spinner pushes, the glass-core turn, and lens-shield contact without a blast.
- [X] T026 In `Code/Player/PlayerAim.cs`, preview the next spike shot along that same flight, stopping at the aim point when it is reachable and otherwise showing bounces until energy runs out, per plan: PlayerAim preview (contradicts). Do not draw a straight segment through a wall. Keep the reticle and hide splash rings.

## Phase 10: Convergence

- [X] T027 CRITICAL: In `Code/Rounds/FloorSpike.cs`, stop calling `Remove` after the bare hit, the last electrify tick, or the warhead blast per FR-004, FR-009, FR-010, FR-011, FR-013, FR-014, US1/AC2, US1/AC4, US3/AC5, US4/AC8, US4/AC9, SC-002, SC-004, SC-005, and SC-006 (contradicts). Keep `Claimed` for the rest of the spike's life so a second bare hit, a second tick sequence, and a second blast cannot start, including after the sequence has finished. Leave the spike lying after that one sequence. `DropSpent` stays inside `Remove`, so the round does not return on the step, the last tick, or the blast.
- [X] T028 In `Code/Rounds/FloorSpike.cs`, keep counting `Life` after the spike is claimed and after its one sequence has finished, only while the fight is not frozen, per FR-005, FR-012, US1/AC3, US2/AC1, US2/AC2, US2/AC3, US4/AC10, and SC-003 (contradicts). Reaching 0 calls `Remove` with no damage, drops any remaining ticks, and does not detonate a mine that has not fired. A mine that already fired stays until that removal. Negative epic life does not expire on its own; lap clear still removes that spike after a step. Stepping does not reset or pause `Life`.

## Phase 11: Convergence

- [X] T029 CRITICAL: In `Code/Rounds/SpikeDelivery.cs` and `Code/Player/PlayerAim.cs`, hit an enemy the way one pellet of this shot does per FR-001, FR-014, US1/AC5, SC-001, and SC-004 (contradicts). Use `PelletShare`, the shield, pierce, kick, stun, and a splash when `Splash > 1`, through `Blast` with `breakBlocks: false` and `ExtraSplash`. Any enemy contact forbids planting, including when pierce or a bounce off the body keeps the flight going. A flight that ends without a cube calls `ReleaseOne` and does not `Fetch` home. Do not use `RoundProjectile`. The preview stops at the first enemy.
- [X] T030 CRITICAL: In `Code/Rounds/FloorSpike.cs`, deal `Share` to every enemy who newly enters `Radius + 16`, with the same shield, shove, and stun as a pellet, per FR-004, FR-010, FR-013, US1/AC2, US4/AC2, US4/AC6, US4/AC7, SC-002, and SC-006 (contradicts). Leaving and entering again deals `Share` again. Standing still does not repeat it. The first entry on a mine calls `Blast` once, including `ExtraSplash`, with `breakBlocks: false`, and that entry still takes `Share`. Later entries do not blast. Remove the electrify tick sequence on the spike. Life expiry and lap clear still deal no damage and do not detonate an unfired mine.
- [X] T031 In `Code/Rounds/SpikeLink.cs` and `Code/GameLoop.cs`, draw a straight lightning segment between every pair of lying spikes spawned with `Beam`, using `LightningPath.Bolt` and `max(8, BeamWidth)`, per FR-011, FR-012, and SC-009 (missing). A crossing deals `max(1, Damage)` once per entry, not `PelletShare`. A shield that would take the beam takes the line the same way. Without `Ghost` the segment stops at the first wall. With `Ghost` it reaches the other spike. Do not hurt the player, break a path block, jump `BeamArc`, or start `LaserBeam`. One spike draws no line. Removing a spike removes its lines with no damage.
