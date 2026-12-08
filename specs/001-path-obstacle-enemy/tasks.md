---
description: "Task list for the ring path-blocker enemy"
---

# Tasks: Враг-преграда на кольце

**Input**: Design documents from `/specs/001-path-obstacle-enemy/`

**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/blocker-behavior.md, quickstart.md

**Tests**: Не запрашивались. Отдельных тестовых задач нет. Проверка — прогон quickstart.md в редакторе.

**Organization**: Задачи разложены по пользовательским историям, чтобы каждую можно было сделать и проверить отдельно.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: Можно делать параллельно (другие файлы, нет зависимости от незавершённых задач)
- **[Story]**: История, к которой относится задача (US1, US2, US3)
- В каждой задаче указан путь к файлу

## Path Conventions

Игровой код в `Code/`, настройка волны в `Assets/settings/`. Новый тип только у преграды: `Code/Enemies/PathBlock.cs`. Остальное — правки существующих файлов из plan.md.

## Phase 1: Setup (Shared Infrastructure)

**Purpose**: Зарегистрировать вид, без поведения на кольце

- [X] T001 Add `data-model.md` `EnemyKind.Blocker.Kind` to the enum in `Code/Enemies/Enemy.cs`. Map `data-model.md` `EnemyKind.Blocker.Radius` and `data-model.md` `EnemyKind.Blocker.Scrap` through `EnemyConfig.Of` in `Code/Settings/EnemyConfig.cs` and `Assets/settings/enemy.omrenemy`, together with the seek speed and hold distance named in that same `EnemyKind.Blocker` section

---

## Phase 2: Foundational (Blocking Prerequisites)

**Purpose**: Куб и его список на круге, без погони, остановки и выстрела

**⚠️ CRITICAL**: Истории не начинать, пока эта фаза не закончена

- [X] T002 Create `Code/Enemies/PathBlock.cs` that can spawn and destroy the placeholder cube, storing `data-model.md` `PathBlock.Model`, `data-model.md` `PathBlock.Tint`, `data-model.md` `PathBlock.Along`, `data-model.md` `PathBlock.Across`, `data-model.md` `PathBlock.Height`, `data-model.md` `PathBlock.Flat`, `data-model.md` `PathBlock.TravelMark`, `data-model.md` `PathBlock.Angle`, and `data-model.md` `PathBlock.Owner`
- [X] T003 Keep the live `PathBlock` list on `Code/GameLoop.cs` and destroy every block inside `ClearEnemies`, so a new lap, boss fight, and other arena cleanup start empty

**Checkpoint**: Куб умеет появиться и исчезнуть вместе с кругом. Враг ещё не ставит его, бег его не видит

---

## Phase 3: User Story 1 - Преграда на пути, который игрок ещё не прошёл (Priority: P1) 🎯 MVP

**Goal**: Синий враг заранее ставит белый куб на ещё не пройденной дуге. Бег у куба останавливается. Одно повреждающее попадание убирает куб, и бег продолжается сам

**Independent Test**: В обычном круге с одним таким врагом бежать вперёд, не ломая преграду рывком. Куб появляется впереди. Игрок останавливается рядом. Одно попадание убирает куб, и бег продолжается без других действий

### Implementation for User Story 1

- [X] T004 [P] [US1] Dress `Blocker` in `Code/Enemies/Enemy.cs` with `data-model.md` `EnemyKind.Blocker.Model` and `data-model.md` `EnemyKind.Blocker.LiveTint`, setting the skinned renderer tint before `PaintDressed` captures its base color
- [X] T005 [US1] Choose a random valid placement in `Code/Enemies/Enemy.cs` using `data-model.md` `Точка закладки.TravelMark`, `data-model.md` `Точка закладки.Angle`, and `data-model.md` `Точка закладки.Approach`, including that section's checks. Depends on T004 because both edit `Code/Enemies/Enemy.cs`
- [X] T006 [US1] In `Code/Enemies/Enemy.cs`, move `data-model.md` `EnemyKind.Blocker.Flat` to the chosen approach, place one `PathBlock` on arrival, retreat off that angle, and drop the point if the player reaches `Точка закладки.TravelMark` first. Do not run shooter fire or shield logic for this kind. Depends on T005
- [X] T007 [P] [US1] In `Code/Player/RingRunner.cs`, clamp a non-dash forward step at the near edge derived from `data-model.md` `PathBlock.TravelMark` and `data-model.md` `PathBlock.Along`. Leave the round, aim, and fire running while the player stands beside the cube
- [X] T008 [P] [US1] In `Code/Rounds/RoundProjectile.cs`, a hit with damage greater than 0 destroys the overlapped `data-model.md` `PathBlock.Flat` block and stops a non-piercing shot there; damage 0 leaves the block. Pierce and splash keep their existing shot rules
- [X] T009 [P] [US1] In `Code/Rounds/LaserBeam.cs`, stop the beam on `data-model.md` `PathBlock.Flat` and destroy the block when that beam tick deals damage greater than 0
- [X] T010 [P] [US1] In `Code/Rounds/RoundCombat.cs`, a blast with damage greater than 0 destroys each `PathBlock` whose `data-model.md` `PathBlock.Flat` lies in the blast
- [X] T011 [P] [US1] Spawn one `Blocker` from `SpawnWave` in `Code/GameLoop.cs` using `data-model.md` `EnemyKind.Blocker.Health / MaxHealth` from the current wave body health. Do not add one in `SpawnBoss`

**Checkpoint**: История 1 проверяется сама. Рывок сквозь куб ещё не обещан

---

## Phase 4: User Story 2 - Рывок мимо преграды (Priority: P2)

**Goal**: Готовый рывок проносит игрока за куб и не ломает его. Позже тот же куб снова останавливает бег. После прохода враг может занять новую точку впереди, старый куб остаётся

**Independent Test**: Остановиться у уже поставленного куба и нажать рывок. Игрок оказывается за кубом и снова бежит. Куб на месте. Следующая встреча с ним снова останавливает бег

### Implementation for User Story 2

- [X] T012 [P] [US2] In `Code/Player/RingRunner.cs`, skip the walk clamp while `Dashing` and, if that step ends inside the block, move past the far edge from `data-model.md` `PathBlock.TravelMark` and `data-model.md` `PathBlock.Along` in the dash direction. Leaving the dash inactive must keep the Phase 3 clamp. Depends on T007
- [X] T013 [P] [US2] In `Code/Enemies/Enemy.cs`, once the player has passed the block, keep that `data-model.md` `PathBlock.Owner` cube and allow a new `data-model.md` `Точка закладки.TravelMark` ahead. Depends on T006

**Checkpoint**: Истории 1 и 2 работают. Рывок и выстрел дают разный результат на одном кубе

---

## Phase 5: User Story 3 - Держится в стороне и всё же ранит при столкновении (Priority: P3)

**Goal**: Враг сам не входит в касание. Если касание всё же случилось, урон как у других обычных врагов. Смерть врага не удаляет уже поставленный куб и не создаёт куб, если его ещё не было

**Independent Test**: По пути к точке враг не сокращает дистанцию до касания. Свести игрока с ним вне рывка и сравнить потерю здоровья с другим обычным врагом. Убить врага после установки — куб остаётся. Убить по дороге — куб не появляется

### Implementation for User Story 3

- [X] T014 [US3] While seeking, waiting, or retreating in `Code/Enemies/Enemy.cs`, refuse steps into the player bubble built from `data-model.md` `EnemyKind.Blocker.Radius` and the hold distance in that same section. Depends on T006
- [X] T015 [US3] In `Die` in `Code/Enemies/Enemy.cs`, leave an already placed block alive and clear `data-model.md` `PathBlock.Owner`. Do not create a block when the enemy dies before placement. Depends on T014 because both edit `Code/Enemies/Enemy.cs`
- [X] T016 [P] [US3] Keep `CheckHits` in `Code/GameLoop.cs` applying to every alive enemy, including this kind, using `data-model.md` `EnemyKind.Blocker.Radius`. Do not add a `Blocker` exception or a hit from the cube

**Checkpoint**: Все три истории проверяются по своим независимым тестам

---

## Phase 6: Polish & Cross-Cutting Concerns

**Purpose**: Убедиться, что вид не попал в чужие ветки, и пройти игровой прогон

- [X] T017 Confirm `Code/Locations.cs` does not treat `Blocker` as a boss and that shooter telegraph, shield plate, and glimmer cloak branches in `Code/Enemies/Enemy.cs` stay on their existing kinds
- [ ] T018 Walk through `specs/001-path-obstacle-enemy/quickstart.md` in `Assets/scenes/arena.scene` after T017

---

## Dependencies & Execution Order

### Phase Dependencies

- **Setup (Phase 1)**: Сразу
- **Foundational (Phase 2)**: После T001. Блокирует все истории
- **User Stories (Phase 3+)**: После Phase 2. Дальше по приоритету P1 → P2 → P3
- **Polish (Phase 6)**: После нужных историй

### User Story Dependencies

- **User Story 1 (P1)**: После Phase 2. От US2 и US3 не зависит
- **User Story 2 (P2)**: После Phase 2 и после поставленного куба из US1. T012 зависит от T007, T013 от T006. Сами T012 и T013 друг от друга не зависят
- **User Story 3 (P3)**: После Phase 2 и после хода врага из US1. T014 зависит от T006. T016 можно делать параллельно с T014

### Within Each User Story

- Сначала модель и выбор точки, потом ход и установка, потом врезка в бег и выстрел
- Задачи без [P] на одном файле идут по номеру
- История считается готовой на своём checkpoint

### Parallel Opportunities

- T004, T007, T008, T009, T010 и T011 касаются разных файлов и стартуют вместе после Phase 2
- T005 ждёт T004, T006 ждёт T005: оба в `Code/Enemies/Enemy.cs`
- T012 и T013 можно делать вместе
- T016 можно делать вместе с T014

---

## Parallel Example: User Story 1

```text
# After Phase 2, different files:
T004  Code/Enemies/Enemy.cs          blue shooter model
T007  Code/Player/RingRunner.cs      stop the walk
T008  Code/Rounds/RoundProjectile.cs  shot breaks the cube
T009  Code/Rounds/LaserBeam.cs        beam breaks the cube
T010  Code/Rounds/RoundCombat.cs      blast breaks the cube
T011  Code/GameLoop.cs                one blocker in a normal wave

# Then, still in Code/Enemies/Enemy.cs, in order:
T005  pick the point
T006  walk there and place the cube
```

## Parallel Example: User Story 2

```text
T012  Code/Player/RingRunner.cs   dash passes the cube
T013  Code/Enemies/Enemy.cs       a passed cube stays, a new point may be chosen
```

## Parallel Example: User Story 3

```text
T014  Code/Enemies/Enemy.cs   keep the standoff bubble
T016  Code/GameLoop.cs        contact damage stays on the enemy, not the cube
# Then:
T015  Code/Enemies/Enemy.cs   death does not remove or invent a cube
```

---

## Implementation Strategy

### MVP First (User Story 1 Only)

1. Phase 1: вид и числа
2. Phase 2: куб и очистка круга
3. Phase 3: точка, установка, остановка, выстрел
4. **STOP and VALIDATE**: независимый тест истории 1
5. Показать круг с синим врагом и белым кубом

### Incremental Delivery

1. Setup + Foundational → куб существует и умирает вместе с кругом
2. User Story 1 → игрок упирается в куб и снимает его выстрелом
3. User Story 2 → рывок проносит мимо и оставляет куб
4. User Story 3 → дистанция, касание и куб, который переживает врага
5. Каждая история добавляется к уже работающим, не подменяя их

### Parallel Team Strategy

1. Вместе закончить Phase 1 и Phase 2
2. После этого:
   - Один человек ведёт `Code/Enemies/Enemy.cs` (T004 → T005 → T006)
   - Другой ведёт бег, снаряд, луч, взрыв и спавн (T007–T011)
3. US2 разделить на `RingRunner.cs` и `Enemy.cs`
4. US3: пузырь и смерть в `Enemy.cs`, касание проверить в `GameLoop.cs`

---

## Notes

- [P] = другой файл и нет зависимости от незавершённой задачи
- Метка истории стоит только на задачах фаз US1–US3
- Поля с ограничениями цитируются как `data-model.md` и `Entity.field`, без повторной записи чисел из модели
- Автотесты не добавлять: их нет в спецификации
- Остановиться на checkpoint и проверить историю отдельно

---

## Phase 7: Convergence

- [X] T019 In `Code/Enemies/Enemy.cs` `MoveBlocker`, after a cube is planted immediately choose the next mark further along `TravelledArc`, at least one dash plus the cube length past the previous mark, without waiting for the player to pass or destroy the cube per FR-004 (contradicts)
- [X] T020 In `Code/Enemies/Enemy.cs` `MoveBlocker`, retreat and `EnemyDrive.Halt` only when no further valid mark fits before the lap finish; while a next mark exists keep walking to it per FR-010 (contradicts)
- [X] T021 In `Code/Enemies/Enemy.cs`, keep `LastMark` moving only forward so a destroyed cube is not replaced behind it per spec edge case (contradicts)
