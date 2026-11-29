# Tavlo Milestone 1 — Foundation + Blackjack Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A host opens Tavlo in a browser, friends join by QR code or room code from their phones with nothing installed, and everyone plays blackjack with play chips.

**Architecture:** A pure C# engine library (cards, rule-set envelope, game-module interface, blackjack) runs inside an ASP.NET Core server. The server holds all game state and pushes a per-seat view to each client over SignalR. An Angular single-page app serves host, guest and table screens. The server is authoritative: clients send intents and never receive hidden cards.

**Tech Stack:** .NET 10 (current LTS), ASP.NET Core + SignalR, xUnit (plain `Assert`, no FluentAssertions), Angular (current major, standalone components + signals), `@microsoft/signalr`, `qrcode` (npm), Azure App Service.

**Spec:** `specs/2026-11-28-tavlo-v1-design.md` (project doc). Sections used: §2, §4, §6.1, §6.2, §6.3, §6.4 (Blackjack), §7.

**Milestone sequence (separate plans):** M1 Foundation + Blackjack (this plan) → M2 President → M3 Accounts, saved rule sets, share links, reports → M4 AI setup + cost controls → M5 Testing mode (random bots, automatic checks, practice) → M6 Poker + live house rules.

## Global Constraints

- Guests never install anything or sign in. Joining needs only a room code (or QR) and a display name.
- The server is authoritative. No client payload may ever contain another seat's hidden cards or the dealer's hole card before it is revealed.
- 2–8 players per room. A 9th join is rejected with "This room is full."
- Chips are play money and reset when the room closes. Nothing about chips is persisted.
- Blackjack defaults: six-deck shoe, blackjack pays 3:2, dealer stands on soft 17, double on any two cards, split once, no surrender, starting stack 1,000, minimum bet 10.
- Rule sets use the envelope `{ "formatVersion": 1, "game": "<type>", "name": "<string>", "options": { … } }`. The built-in blackjack rule set is named "Blackjack".
- Built-in content uses clean names. No profanity in shipped strings.
- No real-money features of any kind.
- Browser storage (localStorage) is wrapped in try/catch; the app must work if it throws or is empty.

## Review Focus

1. **A guest's phone sleeps or the page reloads mid-hand.** They should land back in the same seat with the same cards and chips. Test: Task 6 `Rejoin_WithSeatToken_RestoresSameSeat`, Task 7 `Reconnect_MidHand_ReceivesCurrentView`.
2. **Double-tap or out-of-turn actions.** A second "Hit" sent before the view updates, or an action on someone else's turn, must be rejected without changing state or chips. Test: Task 4 `Apply_WhenNotYourTurn_RejectedAndStateUnchanged`, `Apply_StandTwice_SecondRejected`.
3. **Someone joins while a hand is in progress.** They're seated but sit out until the next betting round. Test: Task 4 `AddSeat_MidHand_SitsOutUntilNextRound`.
4. **The player whose turn it is walks away.** The host kicks them; their hand stands, their bet is forfeited, and play moves on. Test: Task 4 `RemoveSeat_OnTheirTurn_AdvancesTurn`.
5. **Two guests choose the same name.** The second becomes "Sam (2)", so turn indicators aren't ambiguous. Test: Task 6 `Join_DuplicateName_GetsSuffix`.

---

## File Structure

```
Tavlo.sln
src/Tavlo.Engine/                    pure library, no ASP.NET references
  Cards/Card.cs                      Rank, Suit, Card record
  Cards/CardNotation.cs              "AS KH 10D" parsing/formatting
  Cards/Shoe.cs                      multi-deck shoe, shuffle, draw, reshuffle
  Random/IRandomSource.cs            + CryptoRandomSource, SeededRandomSource
  Rules/RuleSet.cs                   envelope record + JSON (de)serialization
  Rules/RuleSetValidator.cs          envelope + per-game option validation
  Core/IGameModule.cs                SeatId, GameState, GameIntent, ApplyResult, IGameModule
  Core/GameRegistry.cs               game type -> module
  Blackjack/BlackjackOptions.cs
  Blackjack/HandValue.cs
  Blackjack/BlackjackState.cs
  Blackjack/BlackjackIntents.cs
  Blackjack/BlackjackGame.cs         IGameModule implementation
  Blackjack/BlackjackViews.cs        table + seat views
src/Tavlo.Server/
  Program.cs
  Rooms/RoomCodeGenerator.cs
  Rooms/Room.cs                      seats, tokens, host, game state, lock
  Rooms/RoomRegistry.cs              in-memory rooms, expiry
  Hubs/GameHub.cs                    SignalR hub
  Hubs/HubContracts.cs               DTOs sent to/from clients
tests/Tavlo.Engine.Tests/            one test file per engine file under test
tests/Tavlo.Server.Tests/            RoomTests, RoomRegistryTests, GameHubTests
web/                                 Angular app
  src/app/core/room-connection.service.ts
  src/app/core/seat-storage.ts
  src/app/core/wake-lock.ts
  src/app/pages/home/                 "Host a game" / "Join a game"
  src/app/pages/join/                 /r/:code join form
  src/app/pages/lobby/                QR, code, seated players, host Start
  src/app/games/blackjack/           table + player + host menu components
```

---

### Task 1: Solution scaffold, cards, random sources, shoe

**Files:**
- Create: `Tavlo.sln`, `src/Tavlo.Engine/Tavlo.Engine.csproj`, `tests/Tavlo.Engine.Tests/Tavlo.Engine.Tests.csproj`
- Create: `src/Tavlo.Engine/Cards/Card.cs`, `Cards/CardNotation.cs`, `Cards/Shoe.cs`, `Random/IRandomSource.cs`
- Test: `tests/Tavlo.Engine.Tests/Cards/ShoeTests.cs`, `CardNotationTests.cs`

**Interfaces:**
- Produces:
  - `enum Suit { Clubs, Diamonds, Hearts, Spades }`, `enum Rank { Two = 2, …, Ten = 10, Jack, Queen, King, Ace }`
  - `record Card(Rank Rank, Suit Suit)`
  - `static class CardNotation { IReadOnlyList<Card> Parse(string s); string Format(Card c); }`, using rank tokens `2–10 J Q K A` and suit letters `C D H S`, space-separated
  - `interface IRandomSource { int Next(int maxExclusive); }`; `CryptoRandomSource` (uses `RandomNumberGenerator.GetInt32`) and `SeededRandomSource(int seed)` (tests only)
  - `class Shoe { Shoe(int decks, IRandomSource rng); static Shoe FromOrder(IEnumerable<Card> topFirst); Card Draw(); int Remaining { get; } bool NeedsReshuffle { get; } void Reshuffle(); }`. `NeedsReshuffle` is true once 75% of the shoe has been dealt. `FromOrder` shoes never reshuffle.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void NewShoe_SixDecks_Has312UniqueCountedCards() {
    var shoe = new Shoe(6, new SeededRandomSource(1));
    Assert.Equal(312, shoe.Remaining);
    var cards = Enumerable.Range(0, 312).Select(_ => shoe.Draw()).ToList();
    Assert.All(cards.GroupBy(c => c), g => Assert.Equal(6, g.Count()));
}
[Fact] public void SameSeed_SameOrder() {
    var a = new Shoe(1, new SeededRandomSource(42));
    var b = new Shoe(1, new SeededRandomSource(42));
    Assert.Equal(Enumerable.Range(0, 52).Select(_ => a.Draw()), Enumerable.Range(0, 52).Select(_ => b.Draw()));
}
[Fact] public void NeedsReshuffle_After75PercentDealt() {
    var shoe = new Shoe(1, new SeededRandomSource(1));
    for (int i = 0; i < 38; i++) shoe.Draw();
    Assert.False(shoe.NeedsReshuffle);
    shoe.Draw();                       // 39 of 52 dealt = 75%
    Assert.True(shoe.NeedsReshuffle);
}
[Fact] public void FromOrder_DrawsTopFirst() {
    var shoe = Shoe.FromOrder(CardNotation.Parse("AS 10H 5D"));
    Assert.Equal(new Card(Rank.Ace, Suit.Spades), shoe.Draw());
    Assert.Equal(new Card(Rank.Ten, Suit.Hearts), shoe.Draw());
}
[Fact] public void Parse_RoundTripsFormat() =>
    Assert.Equal("KC 10D 2H", string.Join(" ", CardNotation.Parse("KC 10D 2H").Select(CardNotation.Format)));
[Fact] public void Parse_BadToken_Throws() => Assert.Throws<FormatException>(() => CardNotation.Parse("ZZ"));
```

- [ ] **Step 2: Run tests to verify they fail**
Run: `dotnet test tests/Tavlo.Engine.Tests`
Expected: build failure (types not defined).

- [ ] **Step 3: Implement the types above.** Shuffle with Fisher–Yates driven by `IRandomSource`.

- [ ] **Step 4: Run tests to verify they pass**
Run: `dotnet test tests/Tavlo.Engine.Tests`
Expected: all pass.

- [ ] **Step 5: Commit**
```bash
git add -A && git commit -m "feat(engine): cards, notation, random sources, shoe"
```

---

### Task 2: Rule-set envelope, game-module interface, blackjack options and validation

**Files:**
- Create: `src/Tavlo.Engine/Rules/RuleSet.cs`, `Rules/RuleSetValidator.cs`, `Core/IGameModule.cs`, `Core/GameRegistry.cs`, `Blackjack/BlackjackOptions.cs`
- Test: `tests/Tavlo.Engine.Tests/Rules/RuleSetTests.cs`

**Interfaces:**
- Produces:
  - `record RuleSet(int FormatVersion, string Game, string Name, JsonElement Options)` with `static RuleSet FromJson(string json)` and `string ToJson()` (camelCase)
  - `record ValidationResult(bool IsValid, IReadOnlyList<string> Errors)`
  - `static class RuleSetValidator { ValidationResult Validate(RuleSet rs, GameRegistry registry); }`. It checks `FormatVersion == 1`, that the game is registered, then calls the module's `ValidateOptions`.
  - `readonly record struct SeatId(int Value)`
  - `abstract class GameState`; `abstract record GameIntent` (JSON polymorphic via `[JsonPolymorphic]` with a `"type"` discriminator)
  - `record ApplyResult(bool Ok, string? Error)` with `static ApplyResult Success` and `static ApplyResult Fail(string error)`
  - ```csharp
    interface IGameModule {
        string GameType { get; }
        ValidationResult ValidateOptions(JsonElement options);
        GameState Start(RuleSet rules, IReadOnlyList<SeatId> seats, IRandomSource rng);
        ApplyResult Apply(GameState state, SeatId actor, GameIntent intent, bool actorIsHost);
        IReadOnlyList<GameIntent> LegalIntents(GameState state, SeatId seat);
        object ViewFor(GameState state, SeatId? seat);   // null = table view (public only)
        void AddSeat(GameState state, SeatId seat);
        void RemoveSeat(GameState state, SeatId seat);
    }
    ```
    State is a mutable object owned by the room. `Apply` mutates it only when it returns `Ok`.
  - `class GameRegistry { void Register(IGameModule m); IGameModule Get(string gameType); bool Has(string gameType); }`
  - `record BlackjackOptions(int Decks = 6, string BlackjackPays = "3:2", bool DealerHitsSoft17 = false, bool DoubleAnyTwo = true, int MaxSplits = 1, bool Surrender = false, int StartingStack = 1000, int MinBet = 10)`
  - `static RuleSet BlackjackOptions.BuiltIn()`, which returns name "Blackjack" with all defaults

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void BuiltIn_RoundTripsAndValidates() {
    var rs = RuleSet.FromJson(BlackjackOptions.BuiltIn().ToJson());
    Assert.Equal(1, rs.FormatVersion); Assert.Equal("blackjack", rs.Game); Assert.Equal("Blackjack", rs.Name);
    Assert.True(RuleSetValidator.Validate(rs, Registry()).IsValid);
}
[Fact] public void WrongFormatVersion_Invalid() =>
    AssertInvalid("""{"formatVersion":2,"game":"blackjack","name":"x","options":{}}""", "formatVersion");
[Fact] public void UnknownGame_Invalid() =>
    AssertInvalid("""{"formatVersion":1,"game":"hearts","name":"x","options":{}}""", "hearts");
[Theory]
[InlineData("""{"decks":0}""", "decks")]
[InlineData("""{"decks":9}""", "decks")]
[InlineData("""{"blackjackPays":"2:1"}""", "blackjackPays")]   // allowed: "3:2", "6:5"
[InlineData("""{"startingStack":0}""", "startingStack")]
[InlineData("""{"minBet":2000}""", "minBet")]                  // must be <= startingStack
[InlineData("""{"maxSplits":4}""", "maxSplits")]               // allowed 0..3
public void BadBlackjackOption_Invalid(string options, string field) =>
    AssertInvalid($$"""{"formatVersion":1,"game":"blackjack","name":"x","options":{{options}}}""", field);
// helper AssertInvalid: IsValid false and some error contains the field name
```

- [ ] **Step 2: Run tests to verify they fail**
Run: `dotnet test tests/Tavlo.Engine.Tests --filter RuleSetTests`
Expected: build failure.

- [ ] **Step 3: Implement the types above.** Missing option fields take their defaults. Unknown option fields are an error (the format is strict, spec §6.3).

- [ ] **Step 4: Run tests to verify they pass**
Run: `dotnet test tests/Tavlo.Engine.Tests --filter RuleSetTests`
Expected: all pass. (`BlackjackGame` exists here only as far as `GameType` and `ValidateOptions`; its other members throw `NotImplementedException` until Task 4.)

- [ ] **Step 5: Commit**
```bash
git add -A && git commit -m "feat(engine): rule-set envelope, game module interface, blackjack options"
```

---

### Task 3: Blackjack hand values

**Files:**
- Create: `src/Tavlo.Engine/Blackjack/HandValue.cs`
- Test: `tests/Tavlo.Engine.Tests/Blackjack/HandValueTests.cs`

**Interfaces:**
- Produces: `record HandValue(int Total, bool IsSoft, bool IsBlackjack, bool IsBust)` with `static HandValue Of(IReadOnlyList<Card> cards, bool isSplitHand = false)`. A two-card 21 on a split hand is not a blackjack.

- [ ] **Step 1: Write the failing tests**

```csharp
[Theory]
[InlineData("AS KH", 21, true, true, false)]
[InlineData("AS AH 9D", 21, true, false, false)]
[InlineData("KS QH 5D", 25, false, false, true)]
[InlineData("AS 6H", 17, true, false, false)]
[InlineData("AS 6H 10D", 17, false, false, false)]
[InlineData("AS AH AD AC", 14, true, false, false)]
public void Of_Computes(string cards, int total, bool soft, bool bj, bool bust) {
    var v = HandValue.Of(CardNotation.Parse(cards));
    Assert.Equal((total, soft, bj, bust), (v.Total, v.IsSoft, v.IsBlackjack, v.IsBust));
}
[Fact] public void SplitHand_TwoCard21_NotBlackjack() =>
    Assert.False(HandValue.Of(CardNotation.Parse("AS KH"), isSplitHand: true).IsBlackjack);
```

- [ ] **Step 2: Run to verify fail** — `dotnet test --filter HandValueTests`, expect build failure.
- [ ] **Step 3: Implement `HandValue.Of`.**
- [ ] **Step 4: Run to verify pass.**
- [ ] **Step 5: Commit** — `git commit -am "feat(engine): blackjack hand values"`

---

### Task 4: Blackjack game module (rules, chips, seats)

**Files:**
- Create: `src/Tavlo.Engine/Blackjack/BlackjackState.cs`, `BlackjackIntents.cs`; complete `BlackjackGame.cs`
- Test: `tests/Tavlo.Engine.Tests/Blackjack/BlackjackGameTests.cs`

**Interfaces:**
- Consumes: Task 1 `Shoe`, `Shoe.FromOrder`, `CardNotation`; Task 2 `IGameModule`, `BlackjackOptions`; Task 3 `HandValue`
- Produces:
  - `enum BlackjackPhase { Betting, PlayerTurns, DealerTurn, Settled }`
  - Intents (all `GameIntent`): `PlaceBet(int Amount)`, `Hit`, `Stand`, `Double`, `Split`, `NextRound` (host only), `Rebuy(SeatId Target)` (host only)
  - `BlackjackState` exposes, read-only: `Phase`, `Seats` (per seat: `Stack`, `Bet`, `Hands` as a list of `{ Cards, Bet, Done, Doubled }`, `SittingOut`), `DealerCards`, `CurrentSeat`, `CurrentHandIndex`, `LastResults` (per seat: net chip change for the round)
  - `BlackjackGame : IGameModule` with `GameType = "blackjack"` and an extra test hook `GameState StartWithShoe(RuleSet rules, IReadOnlyList<SeatId> seats, Shoe shoe)`

**Round flow (fixes the choices the spec leaves open):**
- The round starts in `Betting`. Each seat that isn't sitting out places a bet between `MinBet` and its `Stack`. Once every active seat has bet, two cards go to each seat in seat order, then the dealer. Dealing order: each seat one card, dealer up card, each seat a second card, dealer hole card.
- If the dealer's up card is an Ace or ten-value, peek for blackjack. With dealer blackjack the round settles immediately: player blackjacks push, everything else loses. Insurance isn't offered in v1.
- Player blackjacks are paid at once at the configured ratio (3:2 → bet × 1.5, rounded down) and their hand is marked done.
- Turns run in seat order, hand by hand. Hit, Stand, Double (only on the first two cards, and only when `Stack >= hand bet`; draws exactly one card, then the hand is done), Split (two cards of equal rank, splits used `< MaxSplits`, `Stack >= hand bet`; split Aces get one card each and are done).
- Dealer turn: reveal the hole card, then hit to 17. With `DealerHitsSoft17`, hit on a soft 17.
- Settle: win pays 1:1, push returns the bet, bust loses. Phase becomes `Settled`; the host sends `NextRound` to return to `Betting`, which reshuffles first if `NeedsReshuffle`.
- `Rebuy` is allowed only when the target's `Stack < MinBet`, and sets it to `StartingStack`.

- [ ] **Step 1: Write the failing tests** (stacked shoes via `StartWithShoe`; two seats, `S1` and `S2`, unless noted)

```csharp
[Fact] public void Start_AllSeatsGetStartingStack_PhaseBetting()           // Stack == 1000, Phase == Betting
[Fact] public void PlaceBet_BelowMinOrAboveStack_Rejected()                // 5 -> Fail; 1001 -> Fail; stack unchanged
[Fact] public void AllBetsPlaced_DealsTwoEach_PhasePlayerTurns_CurrentSeatS1()
[Fact] public void PlayerBlackjack_PaysThreeToTwo_Immediately()            // bet 10 -> stack 1015, hand done
[Fact] public void SixToFive_PaysTwelveOnTen()                             // options blackjackPays "6:5"
[Fact] public void DealerBlackjack_SettlesRound_PlayerBlackjackPushes()
[Fact] public void Hit_Bust_AdvancesToNextSeat()
[Fact] public void Double_DrawsOneCard_DoublesBet_EndsHand()
[Fact] public void Double_WithThreeCards_Rejected()
[Fact] public void Split_EqualRanks_CreatesTwoHands_PlaysFirstThenSecond()
[Fact] public void Split_BeyondMaxSplits_Rejected()                        // MaxSplits = 1
[Fact] public void SplitAces_OneCardEach_BothDone()
[Fact] public void Dealer_StandsOnSoft17_ByDefault()                       // dealer A6 -> final 17, no draw
[Fact] public void Dealer_HitsSoft17_WhenOptionSet()
[Fact] public void Settle_WinPushLose_StacksCorrect()                      // S1 20 vs dealer 18 -> +10; S2 18 -> 0
[Fact] public void Apply_WhenNotYourTurn_RejectedAndStateUnchanged()       // Review Focus 2
[Fact] public void Apply_StandTwice_SecondRejected()                       // Review Focus 2
[Fact] public void NextRound_NonHost_Rejected()
[Fact] public void Rebuy_OnlyWhenBelowMinBet_SetsToStartingStack()
[Fact] public void AddSeat_MidHand_SitsOutUntilNextRound()                 // Review Focus 3: no cards this round; can bet after NextRound
[Fact] public void RemoveSeat_OnTheirTurn_AdvancesTurn()                   // Review Focus 4: bet forfeited, CurrentSeat == S2
[Fact] public void LegalIntents_OnFirstTwoCards_IncludesHitStandDouble()
```

Write each body with explicit card orders and exact stack assertions, e.g.:

```csharp
[Fact] public void PlayerBlackjack_PaysThreeToTwo_Immediately() {
    // deal order: S1, S2, dealer-up, S1, S2, dealer-hole
    var (g, st) = Start2("AS 9H 7C KD 8S 10D");
    Bet(g, st, S1, 10); Bet(g, st, S2, 10);
    var s = (BlackjackState)st;
    Assert.Equal(1015, s.Seats[S1].Stack);
    Assert.True(s.Seats[S1].Hands[0].Done);
    Assert.Equal(S2, s.CurrentSeat);
}
```

- [ ] **Step 2: Run to verify fail** — `dotnet test --filter BlackjackGameTests`. Expected: failures (`NotImplementedException`).
- [ ] **Step 3: Implement `BlackjackGame` per the round flow above.** `Start` creates `new Shoe(options.Decks, rng)`. Every rejected intent returns `ApplyResult.Fail` with a short player-facing message ("Not your turn", "Bet must be between 10 and 1,000").
- [ ] **Step 4: Run to verify pass** — all `BlackjackGameTests` green.
- [ ] **Step 5: Commit** — `git commit -am "feat(engine): blackjack game module"`

---

### Task 5: Blackjack views (hidden information)

**Files:**
- Create: `src/Tavlo.Engine/Blackjack/BlackjackViews.cs`
- Test: `tests/Tavlo.Engine.Tests/Blackjack/BlackjackViewTests.cs`

**Interfaces:**
- Consumes: Task 4 `BlackjackState`
- Produces:
  - `record BlackjackTableView(string Phase, IReadOnlyList<string> DealerCards, int? DealerTotal, IReadOnlyList<SeatPublic> Seats, int? CurrentSeat, IReadOnlyDictionary<int,int>? LastResults)`. `DealerCards` uses `"??"` for the unrevealed hole card, and `DealerTotal` is null while it's hidden.
  - `record SeatPublic(int Seat, int Stack, IReadOnlyList<HandPublic> Hands, bool SittingOut)`, `record HandPublic(IReadOnlyList<string> Cards, int Total, int Bet, bool Done)`
  - `record BlackjackSeatView(BlackjackTableView Table, int Seat, IReadOnlyList<string> LegalActions)`, where actions are the intent type names (`"hit"`, `"stand"`, `"double"`, `"split"`, `"placeBet"`)
  - `BlackjackGame.ViewFor(state, null)` returns `BlackjackTableView`; `ViewFor(state, seat)` returns `BlackjackSeatView`

Player cards are face up in blackjack, so the only hidden card is the dealer's hole card.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void HoleCard_HiddenInAllViews_DuringPlayerTurns() {
    var (g, st) = DealtTwoSeats("9C 9H 7C KD 8S 10D");   // hole card 10D
    var json = JsonSerializer.Serialize(g.ViewFor(st, null)) + JsonSerializer.Serialize(g.ViewFor(st, S1));
    Assert.DoesNotContain("10D", json);
    Assert.Contains("??", json);
}
[Fact] public void HoleCard_RevealedAfterDealerTurn()
[Fact] public void SeatView_LegalActions_OnlyForCurrentSeat()   // S2 gets [] while S1 is acting
```

- [ ] **Step 2: Run to verify fail.**
- [ ] **Step 3: Implement the views.**
- [ ] **Step 4: Run to verify pass.**
- [ ] **Step 5: Commit** — `git commit -am "feat(engine): blackjack views with hidden hole card"`

---

### Task 6: Rooms — codes, seats, tokens, registry

**Files:**
- Create: `src/Tavlo.Server/Tavlo.Server.csproj`, `Rooms/RoomCodeGenerator.cs`, `Rooms/Room.cs`, `Rooms/RoomRegistry.cs`
- Test: `tests/Tavlo.Server.Tests/RoomTests.cs`, `RoomRegistryTests.cs`

**Interfaces:**
- Consumes: Task 2 `IGameModule`, `GameRegistry`, `RuleSet`, `SeatId`
- Produces:
  - `static class RoomCodeGenerator { const string Alphabet = "BCDFGHJKLMNPQRSTVWXZ"; string Next(IRandomSource rng); }`. Codes are 4 letters with no vowels, so they can't spell words.
  - `record SeatInfo(SeatId Id, string DisplayName, string Token, bool IsHost, bool Connected)`. Tokens are 32 random bytes, base64url.
  - `class Room`:
    - `string Code`
    - `object Lock`
    - `SeatInfo Join(string displayName)`, which throws `RoomFullException` past 8 seats
    - `SeatInfo? Rejoin(string token)`
    - `void Kick(SeatId)`
    - `void SetConnected(SeatId, bool)`
    - `IReadOnlyList<SeatInfo> Seats`
    - `SeatId HostSeat`
    - `void StartGame(RuleSet rules, IGameModule module, IRandomSource rng)`
    - `GameState? State`
    - `IGameModule? Module`
    - `DateTimeOffset LastActivity`
  - `class RoomRegistry`:
    - `Room Create(string hostName, out SeatInfo host)`
    - `Room? Find(string code)`, case-insensitive
    - `int RemoveExpired(DateTimeOffset now)`, which removes rooms with no connected seats for 30 minutes

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void Code_FourCharsFromAlphabet()
[Fact] public void Join_UpToEight_NinthThrowsRoomFull()                      // message "This room is full."
[Fact] public void Join_DuplicateName_GetsSuffix()                            // Review Focus 5: "Sam", "Sam (2)", "Sam (3)"
[Fact] public void Join_TrimsName_RejectsEmptyOrOver20Chars()
[Fact] public void Rejoin_WithSeatToken_RestoresSameSeat()                    // Review Focus 1
[Fact] public void Rejoin_UnknownToken_ReturnsNull()
[Fact] public void Join_AfterGameStarted_CallsModuleAddSeat()                 // Review Focus 3
[Fact] public void Kick_CallsModuleRemoveSeat_AndInvalidatesToken()
[Fact] public void Find_IsCaseInsensitive()
[Fact] public void RemoveExpired_KeepsRoomsWithAConnectedSeat()
[Fact] public void RemoveExpired_DropsRoomIdle30Minutes()
```

- [ ] **Step 2: Run to verify fail** — `dotnet test tests/Tavlo.Server.Tests`.
- [ ] **Step 3: Implement.** The registry is a `ConcurrentDictionary<string, Room>`. A hosted `BackgroundService` calls `RemoveExpired` every minute (wired in Task 7).
- [ ] **Step 4: Run to verify pass.**
- [ ] **Step 5: Commit** — `git commit -am "feat(server): rooms, seats, tokens, registry"`

---

### Task 7: SignalR game hub

**Files:**
- Create: `src/Tavlo.Server/Program.cs`, `Hubs/GameHub.cs`, `Hubs/HubContracts.cs`
- Test: `tests/Tavlo.Server.Tests/GameHubTests.cs` (uses `WebApplicationFactory<Program>` and `Microsoft.AspNetCore.SignalR.Client`)

**Interfaces:**
- Consumes: Task 6 `RoomRegistry`, `Room`; Task 2 `GameRegistry`; Task 4/5 blackjack module and views
- Produces (hub at `/hubs/game`):
  - `Task<JoinResult> CreateRoom(string displayName)` → `record JoinResult(string RoomCode, int Seat, string DisplayName, string SeatToken, bool IsHost)`
  - `Task<JoinResult> JoinRoom(string roomCode, string displayName)`, which throws `HubException("Room not found")` or `HubException("This room is full.")`
  - `Task<JoinResult> Rejoin(string roomCode, string seatToken)`
  - `Task StartGame(string gameType)`, host only. M1 accepts only `"blackjack"` and uses `BlackjackOptions.BuiltIn()`.
  - `Task SendIntent(JsonElement intent)`, deserialized to `GameIntent` by `"type"`
  - `Task Kick(int seat)`, host only
  - Server→client events:
    - `"lobby"` with `record LobbyView(string RoomCode, IReadOnlyList<LobbySeat> Seats, bool GameStarted)`, where `record LobbySeat(int Seat, string Name, bool IsHost, bool Connected)`
    - `"view"` with that seat's `ViewFor(state, seat)` result
    - `"tableView"` with `ViewFor(state, null)`
    - `"rejected"` with `string message`, sent only to the caller
- Each connection is mapped to (room, seat) via `Context.Items`. All mutations happen under `room.Lock`. After any accepted change, every connection in the room gets its own view: seat connections get `"view"`, connections registered as table screens get `"tableView"`.
- `Task<JoinResult?> RegisterTableScreen(string roomCode)` adds a connection that receives only `"tableView"` and occupies no seat (spec §6.2: an optional table screen).

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public async Task HostCreates_GuestJoins_BothReceiveLobbyWithTwoSeats()
[Fact] public async Task JoinUnknownRoom_ThrowsRoomNotFound()
[Fact] public async Task GuestStartGame_Rejected_OnlyHostCanStart()
[Fact] public async Task StartBlackjack_EachSeatReceivesOwnView_NoHoleCardInAnyPayload()   // capture raw JSON of every message
[Fact] public async Task OutOfTurnIntent_SendsRejectedToCallerOnly_NoViewBroadcast()
[Fact] public async Task TableScreen_ReceivesTableViewOnly_NeverSeatView()
[Fact] public async Task Reconnect_MidHand_ReceivesCurrentView()                // Review Focus 1: new connection + Rejoin -> same seat, same cards
[Fact] public async Task Kick_OnTheirTurn_AdvancesTurnForEveryone()             // Review Focus 4
```

- [ ] **Step 2: Run to verify fail.**
- [ ] **Step 3: Implement the hub and `Program.cs`:** register `RoomRegistry` and `GameRegistry` (with `BlackjackGame`) as singletons, add SignalR, add the expiry `BackgroundService`, and serve the Angular build from `wwwroot` with SPA fallback to `index.html`.
- [ ] **Step 4: Run to verify pass** — `dotnet test`. All engine and server tests are green.
- [ ] **Step 5: Commit** — `git commit -am "feat(server): SignalR game hub"`

---

### Task 8: Angular app — home, join, lobby, reconnect, wake lock

**Files:**
- Create: `web/` (Angular workspace; `ng new web --routing --style=scss --ssr=false`), `src/app/core/room-connection.service.ts`, `core/seat-storage.ts`, `core/wake-lock.ts`, `pages/home/*`, `pages/join/*`, `pages/lobby/*`
- Test: `room-connection.service.spec.ts`, `seat-storage.spec.ts`, `join.component.spec.ts`

**Interfaces:**
- Consumes: Task 7 hub methods, events and DTOs. Mirror `JoinResult`, `LobbyView`, `LobbySeat` as TS interfaces in `core/contracts.ts`.
- Produces:
  - `RoomConnectionService`:
    - signals: `lobby: Signal<LobbyView | null>`, `view: Signal<unknown | null>`, `tableView: Signal<unknown | null>`, `lastRejection: Signal<string | null>`, `status: Signal<'disconnected'|'connecting'|'connected'|'reconnecting'>`
    - methods: `createRoom(name)`, `joinRoom(code, name)`, `rejoin(code)`, `startGame('blackjack')`, `sendIntent(intent: {type: string, …})`, `kick(seat)`, `registerTableScreen(code)`
    - uses `withAutomaticReconnect()`; on its `onreconnected` and on page load it calls `Rejoin` with the stored token
  - `seatStorage.save(code, token)`, `seatStorage.load(code): string | null`, both wrapped in try/catch (Global Constraints)
  - `requestWakeLock(): Promise<() => void>`, which is a no-op when the browser lacks support and re-acquires on `visibilitychange`
  - Routes: `/` home, `/r/:code` join (the QR target), `/room/:code` lobby/game

**Behavior pinned:**
- The join URL encoded in the QR is `${location.origin}/r/${code}`.
- The lobby shows the code in large type, the QR code (from the `qrcode` npm package), and the seated names with connection dots. Only the host sees "Start blackjack", and it's enabled at 2+ seats.
- The join form has one input, "Your name" (max 20 characters), and a "Join" button. Errors from the hub show inline. Visiting `/r/:code` with a stored token for that code rejoins automatically.
- The home page has "Host a game" and "Join a game" (a code field). Typed codes are uppercased.

- [ ] **Step 1: Write the failing tests**

```ts
it('seatStorage.load returns null when localStorage throws', ...);
it('join form rejects empty and >20-char names', ...);
it('rejoin is attempted on init when a token is stored for the route code', ...);   // mock HubConnection
it('lastRejection updates on "rejected" event', ...);
```

- [ ] **Step 2: Run to verify fail** — `cd web && npx ng test --watch=false`.
- [ ] **Step 3: Implement the pages and services.** Use `ng build` output to `../src/Tavlo.Server/wwwroot`.
- [ ] **Step 4: Run to verify pass** — the same command, all green.
- [ ] **Step 5: Commit** — `git commit -am "feat(web): home, join, lobby, reconnect, wake lock"`

---

### Task 9: Blackjack UI

**Files:**
- Create: `web/src/app/games/blackjack/blackjack-player.component.ts|html|scss`, `blackjack-table.component.*`, `host-menu.component.*`, `card.component.*` (original card face design, spec §10)
- Test: `blackjack-player.component.spec.ts`

**Interfaces:**
- Consumes: Task 8 `RoomConnectionService.view` / `tableView`; Task 5 view shapes, mirrored as TS interfaces `BlackjackSeatView`, `BlackjackTableView`, `SeatPublic`, `HandPublic`

**Behavior pinned:**
- Player screen (spec §6.2, one device per person): dealer row on top; all seats in compact form, with the current seat highlighted; own seat large at the bottom with a stack, a bet entry (quick chips 10/25/100 plus a field) and action buttons rendered only from `LegalActions`.
- After a button is tapped, all action buttons disable until the next `view` arrives (UI half of Review Focus 2).
- The host menu sits behind a "Host" button on the host's player screen and includes Next round (when `Settled`), Rebuy (for seats below the minimum bet) and Kick (with confirmation).
- The table screen (`/room/:code?table=1`) shows public information only, in large type, and requests a wake lock.
- Rejections appear as a toast with the hub message.
- Round results show each seat's net change ("+15", "−10") until the next round.

- [ ] **Step 1: Write the failing tests**

```ts
it('renders only the buttons listed in legalActions', ...);
it('disables actions after a tap until the next view', ...);
it('shows "??" card back for hidden hole card', ...);
```

- [ ] **Step 2: Run to verify fail.**
- [ ] **Step 3: Implement the components.**
- [ ] **Step 4: Run to verify pass.**
- [ ] **Step 5: Manual verification.** Run `dotnet run --project src/Tavlo.Server`, then open three browser windows: host, guest, and guest on the table screen.
  - The host creates a room. Guest 1 joins with the code and guest 2 opens `/r/CODE`. The host starts blackjack and everyone bets.
  - Play a hit, a stand, a double and a split. Reload guest 1 mid-hand and confirm the same seat and cards come back. Kick guest 2 on their turn.
  - Expected: no errors in the browser console, and the hole card shows as a card back until the dealer's turn.
- [ ] **Step 6: Commit** — `git commit -am "feat(web): blackjack player, table and host screens"`

---

### Task 10: Deploy to Azure and phone test

**Files:**
- Create: `.github/workflows/deploy.yml` (build Angular → `wwwroot`, `dotnet publish`, deploy to App Service), `src/Tavlo.Server/appsettings.Production.json`

**Pinned:**
- One Azure App Service (Linux) hosts both the server and the static Angular build, with **Web sockets turned on**, HTTPS only, and ARR affinity on (a single instance in M1; scaling out with Azure SignalR Service comes later, spec §10).
- Phones need HTTPS for the wake lock and secure storage, which is why testing happens on the deployed site rather than over the local network.

- [ ] **Step 1: Create the App Service with web sockets enabled; add the publish profile as a GitHub secret.**
- [ ] **Step 2: Push and confirm the workflow goes green.**
- [ ] **Step 3: Phone test with real devices.** Use one iPhone (Safari) and one Android (Chrome) as guests and any device as host. Scan the QR code, play three rounds, lock one phone for 30 seconds mid-hand and unlock it.
  - Expected: the phone that was locked resumes in the same seat, without re-entering a name.
- [ ] **Step 4: Commit** — `git commit -am "chore: Azure deploy workflow"`

---

## Self-review notes

- **Spec coverage (M1 scope):**
  - §2.1 no-download join → Tasks 6–8
  - §2.2.1 Blackjack → Tasks 3–5, 9
  - §4 anti-cheat → Tasks 5 and 7 payload tests
  - §6.1 → Tasks 6, 7, 10
  - §6.2 → Tasks 8, 9 (table screen via `RegisterTableScreen`)
  - §6.3 envelope, versioning, strict validation → Task 2
  - §6.4 blackjack defaults, rebuy, chips reset → Tasks 2, 4. Chip reset holds because nothing is persisted.
  - Everything else is deferred to M2–M6, listed at the top.
- **Interpretation of §6.3 for M1:** the rule format is a common envelope plus a strict, per-game option schema that game modules run. The card toolkit grows in M2 (passing cards, ranks) and M6 (card modifiers, betting rounds).
- **Not in M1 on purpose:** insurance and surrender in blackjack (spec defaults to no surrender; insurance is unmentioned and left out).
