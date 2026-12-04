# Party Games

Three party games for people who are already together on a call. Somebody creates a room,
reads out the 4-letter code, everyone else types it in — and that is the whole setup. Rooms
are temporary: state is in-memory only and a room is evicted after an hour of inactivity.

- **Aspire 17** orchestration, **Blazor Server** UI on **.NET 11** — no JS framework
- Rooms are joined with a 4-letter code or a shared link; refreshing the page rejoins your
  seat, since identity lives in `localStorage`
- You pick the game when you create the room, so a code already knows what it is; from the
  result screen the host can switch the room to a different game without anyone rejoining
- Every game hides what it has to hide in the snapshot each browser receives, not in the
  markup — see *How real-time works* below

## The games

### Just One — 3–12 players, cooperative

One player guesses a mystery word; everyone else secretly writes a one-word clue — but
identical clues cancel out and are never shown. Standard rules: 13 cards per game, the
guesser picks a number 1–5, duplicate clues auto-cancel (case- and accent-insensitive)
plus tap-to-cancel for the variants, exact guesses auto-score, near-misses go to an
accept/reject vote, and a wrong guess burns the next card too. Mid-game joiners spectate
until the next game, and the host can skip a stuck player or a stuck round.

### Flip 7 — 3–20 players, push your luck

Hit for one more card or stay and bank what you have. A second card of a number you
already have busts you and the round's points are gone. Seven distinct numbers is a
Flip 7: fifteen bonus points, and the round ends on the spot. Modifier cards add to your
total or double it, and the three action cards — Freeze, Flip Three, Second Chance — are
given to a player at the table, which is where most of the arguing happens. First to 200
wins. The box says 3+ with no cap; 20 is ours, because past that everyone spends the
round waiting.

### Cockroach Poker — 2–6 players, bluffing

Slide a card face down to somebody and say what it is: "this is a toad." They can call it
true, call it a lie — whoever was wrong keeps the card, face up in front of them — or
commit to passing it on, which earns them a look at it and a claim of their own to make
to somebody who has not seen it yet. Collect four of one creature and you lose; run out
of cards on your turn and you lose too. Head to head there are only two people to lie to,
so ten cards are set aside unseen and it takes five of a creature to lose.

## Screenshots

These show **Just One**; the other two games have their own screens.

| Create or join | Lobby | Pick a number |
| :---: | :---: | :---: |
| ![Home screen](docs/screenshots/home.png) | ![Lobby with three players](docs/screenshots/lobby.png) | ![Guesser picks a number 1–5](docs/screenshots/number-pick.png) |

| Write a clue | Check for duplicates | Guess |
| :---: | :---: | :---: |
| ![Clue writing with the mystery word](docs/screenshots/clue-writing.png) | ![Clue review before revealing](docs/screenshots/clue-review.png) | ![Guesser sees the surviving clues](docs/screenshots/guessing.png) |

| Close enough? | Round result | Game over |
| :---: | :---: | :---: |
| ![Judging a near-miss guess](docs/screenshots/judging.png) | ![Round result](docs/screenshots/round-result.png) | ![Final score and recap](docs/screenshots/game-over.png) |

## Run it

Prerequisites: the [.NET 11 SDK](https://dotnet.microsoft.com/download) and the
[Aspire CLI](https://aspire.dev/get-started/install-cli/) (17.x), which supplies the
dashboard and orchestrator the AppHost needs.

```bash
aspire run                                 # foreground, with the Aspire dashboard
aspire start                               # or detached; `aspire stop` to end it
# or, standalone (same app, fixed ports):
dotnet run --project src/Party.Web         # http://localhost:5201
```

The web app always listens on **http://localhost:5201** (launch profile), under both the
AppHost and standalone runs.

## Host for friends via dev tunnels

The AppHost includes Aspire's native dev tunnels integration (`Aspire.Hosting.DevTunnels`):
a `tunnel` resource fronts the game's http endpoint with anonymous access enabled, so
`aspire run` is all it takes — the public
`https://….devtunnels.ms` URL appears on the **tunnel** resource in the Aspire dashboard.
Share that URL (or URL + room code) with your friends.

One-time setup: install the [devtunnel CLI](https://learn.microsoft.com/azure/developer/dev-tunnels/get-started#install)
and run `devtunnel user login`. If the CLI is missing the tunnel resource reports it in
the dashboard and the game still runs locally on port 5201.

Notes:
- The tunnel exposes the **http** endpoint; dev tunnels terminate TLS at the edge, and
  the app deliberately does not redirect to its local https endpoint.
- WebSockets (Blazor's circuit transport) work through dev tunnels out of the box.
- Guests may see a one-time anonymous-access interstitial on first visit — just continue.
- Don't want the tunnel on a given run? Comment out the `AddDevTunnel` block in
  `src/Party.AppHost/AppHost.cs`, or run the web project standalone.

## Project layout

```
src/Party.AppHost                 Aspire app host (run this)
src/Party.ServiceDefaults         OpenTelemetry / health checks / service discovery defaults
src/Party.Core                    Game-agnostic room primitives (room codes, rule errors)
src/Party.JustOne                 Just One engine — rules state machine, no ASP.NET deps
src/Party.Flip7                   Flip 7 engine — same shape, its own rules
src/Party.CockroachPoker          Cockroach Poker engine — same shape again
src/Party.Web                     Blazor Server app: rooms, real-time fan-out, UI for all three
tests/Party.Core.Tests            TUnit tests for the shared room primitives
tests/Party.JustOne.Tests         TUnit tests for the Just One engine
tests/Party.Flip7.Tests           TUnit tests for the Flip 7 engine
tests/Party.CockroachPoker.Tests  TUnit tests for the Cockroach Poker engine
tests/Party.Web.Tests             Tests for the web layer — views, snapshots, information hiding
```

The `Party.*` naming is what lets three games share the room layer; `Party.Core` holds what
is genuinely game-agnostic, and each engine stays a plain synchronous library that knows
nothing about ASP.NET.

How real-time works: a singleton `RoomManager` holds each room behind a lock
(`RoomHandle`); every mutation raises a `Changed` event and each player's Blazor circuit
re-renders from an immutable per-viewer snapshot (`RoomView`, `Flip7View`,
`CockroachPokerView`). Information hiding happens in the snapshot, so the Just One
guesser's browser never receives the mystery word or unrevealed clues, and the Cockroach
Poker holder's browser never receives the face of the card in front of them.

## Tests

```bash
dotnet test                                      # all test projects
dotnet run --project tests/Party.JustOne.Tests   # or run one directly
```

`global.json` selects the Microsoft.Testing.Platform runner, which is what TUnit uses;
without it `dotnet test` fails looking for VSTest.

## Manual smoke script — Just One (multi-browser)

1. Open three browser windows (use private windows so each gets its own identity),
   create a Just One room as the host, join with the other two.
2. Start the game, pick a number, submit `Café` and `cafe` as clues → both get struck
   through in review; reveal → guesser sees no clues; pass.
3. Next round: distinct clues, tap one to cancel/uncancel it, reveal, guess the word with
   different casing → auto-scores.
4. Wrong guess → reject in the judgment step → two cards gone.
5. Refresh a window mid-round → same seat; join with a fourth window mid-game → spectator
   until the next game.

## Manual smoke script — Cockroach Poker (multi-browser)

1. Open four private windows, create a Cockroach Poker room as the host, join with the
   other three. Start the game: everyone gets a hand, one player leads.
2. As the leader, offer a card to somebody and claim a creature. In the receiver's window
   the card is a plain back — confirm the face is nowhere on that screen, including in the
   page source, and that the offerer's window still shows what they really sent.
3. Have the receiver **pass it on** instead of calling: they now see the face, choose a new
   target and a new claim, and the chain shows both claims. Pass it round until only one
   player is left who has not held it — that last one must call, and the pass buttons are
   gone.
4. Call one true and one false in later chains, and check each time that the card lands in
   front of whoever was wrong — the claimant who just handed it over, not whoever started
   the chain.
5. Keep feeding one player the same creature until they have four of it → they lose, and
   the game-over screen names the creature and shows everyone's last hand.
6. Also try passing **without looking**: the feed says so, and the claim is made blind.
7. Head to head: two windows only. The lobby says five of a creature loses, ten cards are
   set aside before the deal, and the game-over screen reveals those ten. Then use
   *play again* and confirm the lobby is back to advertising four.
