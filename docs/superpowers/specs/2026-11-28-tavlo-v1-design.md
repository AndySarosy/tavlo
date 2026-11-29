# Tavlo v1 — Design

*Date: 2026-11-28 · Owner: Andy · Status: for approval*
*Formerly "PlayGent" — renamed to avoid a collision with playgent.com, an active AI-games company.*

Legend: **[Andy]** = Andy decided. **[Proposed]** = Claude's call; it stands unless Andy changes it.

---

## 1. Intent — what and why

Tavlo makes in-person game night easier. One person hosts, and friends in the same room join from their own phones or tablets **without downloading anything** [Andy]. It starts with card games and grows into trivia and similar games [Andy].

What sets it apart from what exists:
- **The host needs only a phone.** No console, PC or TV required. Jackbox, by contrast, needs the host to own and run a game on a console, PC or streaming box. A TV is an upgrade, not a requirement.
- **Card games with your group's own house rules**, e.g. President (also called Scum or Asshole), which every group plays a bit differently [Andy].
- **AI-assisted setup:** the host names a game, the AI asks about the common variants, and the answers become a saved, shareable rule set. Setup must be easy [Andy].
- **Rules that change during play:** in Tavlo poker, the winner of a hand can add, change or reset a rule [Andy].
- **Nobody installs anything.** Close competitors require an installed app: Play Table (TV as the table, hands on phones) and Shuff (make-your-own card games).

**Success:** the friend group plays blackjack, President and house-rules poker at someone's place, everyone joins in under a minute, and nobody installs anything.

## 2. Goals (v1)

1. The host starts a game; guests join by scanning a QR code or typing a short room code in their browser [Andy: no download; Proposed: QR + code].
2. Three built-in games, built in this order [Proposed order]:
   1. **Blackjack** [Andy]
   2. **President**, using a common rule set (§6.4) [Andy: common rules]
   3. **Texas Hold'em poker with live house rules** (§6.5) [Andy: add poker; Proposed: Hold'em]
3. **AI setup** of house-rule variants for these three games only. For any other game the AI says plainly "not yet" [Andy, choosing Claude's pick].
4. **Testing mode** to try out a new rule set before playing it with people [Andy].
5. **Sharing by link:** anyone with the link can play a saved rule set [Andy].
6. Phones and tablets only in v1 [Andy]. Designed so a TV can be added later [Andy].

## 3. Non-goals (v1)

- Real money of any kind. Chips are play money only [Proposed].
- Trivia and non-card games. The engine must not rule them out (§6.3) [Andy: cards first].
- AI setup for games beyond blackjack, President and poker (no tricks, trump suits or teams yet) [Andy].
- A public game library, browsing, search or rankings [Andy: link sharing only].
- Smart bots that play to win. Testing bots only pick random legal moves [Proposed].
- Voice or text chat. Everyone is in the same room [Proposed].
- Remote play with people in other places. The architecture nearly allows it, but it isn't designed or tested for v1 [Proposed].
- Native app-store apps (§5) [Andy: approach A].
- A TV as a supported table screen [Andy: later].
- Paid plans. v1 is free; the account model leaves room for a subscription later (§6.8) [Andy].

## 4. Anti-goals — failure even if it "works"

- A guest has to install something, create an account, or fiddle to join.
- AI-made rules that break mid-game (stuck turns, illegal states).
- A guest's device can cheat by tampering with the browser (seeing other hands, stacking the deck).
- Setup that feels like a settings screen rather than a short conversation.
- Built-in content that's crude by default. The built-in game is called "President"; users may name their own rule sets however they like.
- AI costs running away because anyone with a link can trigger them.

## 5. Approaches considered

All three share the same core: an authoritative game server in C#.

| | **A. All web (chosen)** | B. Native host app + web guests | C. Web now, wrapped for stores later |
|---|---|---|---|
| Host uses | The same Angular web app as guests, plus host controls | A native iOS/Android app | The web app; later also a store app wrapped with Capacitor |
| Pros | One codebase in Andy's stack; no store review; instant updates; "no download" is true for the host too; payments can go straight through the web | Store discovery; built-in AirPlay/Chromecast; push notifications | One codebase; store presence later |
| Cons | No store listing; TV only through a smart-TV browser or mirroring; keeping the screen awake relies on the browser's Wake Lock feature | Two front ends; store review every release; store rules for user content from day one | Apple may reject thin web wrappers, so the store version needs real native features |

**Decision [Andy]: A for v1.** C is the path once a store listing matters; nothing in A blocks it.

## 6. The design

### 6.1 Architecture [Proposed, within approach A]

- **Front end:** an Angular single-page app, optionally installable as a PWA. Three views: *Host*, *Table screen*, *Player screen*.
- **Back end:** ASP.NET Core on Azure, with **SignalR** for real-time room traffic.
- **The server is authoritative.** The deck, shuffling, rule enforcement, hidden information and turn order all live on the server. Clients send *intents* ("play these cards", "hit", "raise 50"); the server checks them and sends each player their own view. No client ever receives another player's hidden cards.
- **Rooms:** the host creates a room and the server issues a short room code plus a QR code (a URL containing the code). Guests join with a display name only.
- **Reconnecting:** a guest whose phone sleeps or whose browser reloads gets their seat back, using a per-room token stored in the browser, or by re-entering their name and the code.
- **Keeping the screen awake:** any device showing the table asks the browser for a Screen Wake Lock.
- **Data:** a database for accounts, rule sets, reports and usage counts (Azure SQL or Cosmos DB, builder's call). Live game state stays in server memory for the life of the room.
- **Room size:** 2–8 players.

### 6.2 Screens [Andy: keep the TV in mind; Proposed: the layout]

- **Default, one device per person:** every phone, the host's included, shows the table state plus that person's own hand. There's no shared screen. "The host needs only a phone" stays true [Andy, choosing Claude's pick].
- **Optional table screen:** if there's a spare phone or tablet (or, later, a TV), it can join as a table screen that shows only public information (dealer's cards, the pile, the board, whose turn it is, scores, active house rules). Player screens can then show less table detail.
- **Host controls** (start, deal, pause, kick a player, adjust chips, approve a rule change) sit in a host menu on the host's own player screen.

### 6.3 Engine and the rule format [Proposed — the central decision]

- A **general engine** handles rooms, seats, turns and rounds, phases, scoring, chips, and what each screen may see. It knows nothing about cards specifically.
- A **card toolkit** handles decks, hands, piles, dealing, passing cards between players, private and public zones, and poker hand ranking. Card games use it as a module.
- Each game is a **rule set written in a strict, declarative rule format**: JSON with a published schema, run by the engine. The built-in games use the same format as AI-made ones.
- **The AI never writes code.** It only fills in the rule format. The engine checks every rule set (against the schema, then for logical problems) before it can be played. This keeps shared links safe to run and stops a bad AI answer from breaking a game.
- The format's reach is the product's ceiling: whatever it can't express, the AI can't set up. In v1 it must express blackjack, President and Hold'em with their common variants, including:
  - hidden hands, a public pile or board, dealer vs. players, and player vs. player
  - passing cards between players based on last round's finishing order
  - passing, skipping, players going out, round end, and ranks carrying over to the next round
  - betting rounds, blinds, pots and side pots, folding, showdown
  - **card modifiers** for poker house rules: a card or rank can be *dead* (can't be part of a hand, e.g. "kings don't count"), *wild*, or have its value changed
  - per-game options, e.g. whether 2s clear the pile, how many cards are traded, blackjack payout, whether the dealer hits soft 17, which blackjack splits and doubles are allowed, blind sizes
- Every rule set records the **rule-format version** it was built with, so old links keep working as the engine grows.

### 6.4 Built-in games [Andy: President uses common rules; Proposed: the specifics]

**Blackjack**
- The server is always the dealer. There's no player bank.
- Players bet play chips each hand. Everyone starts the room with the same stack (the host sets it; default 1,000). A player who goes broke can rebuy from the host menu. Chips reset when the room closes.
- Defaults: one six-deck shoe, blackjack pays 3:2, the dealer stands on soft 17, double down on any two cards, split once, no surrender. All of these are options the AI can change.

**President (common rule set)**
- 3–8 players, one 52-card deck, no jokers by default. Card order from low to high: 3 … A, 2.
- The player holding the 3 of clubs leads the first round. After that, the previous round's President leads.
- Lead a single, pair, triple or four of a kind. Each following play must be the same count and higher in rank. Players may pass. When everyone else passes, the pile clears and the last player to play leads again.
- First player out becomes President, last out becomes Scum. With 4 or more players, second place is Vice-President and second-to-last is Vice-Scum.
- Trading at the start of each round after the first: Scum gives President their 2 best cards, and President gives back any 2. Vice-Scum gives Vice-President their 1 best card, and gets any 1 back.
- AI setup offers the common variants: jokers, 2s clear the pile, four of a kind clears the pile, a "revolution" that flips the order, number of cards traded, and a ban on going out on a 2.

### 6.5 Poker with live house rules [Andy: the rule mechanic; Proposed: the specifics]

- **Base game:** Texas Hold'em, no-limit, play chips, 2–8 players. The host sets the starting stack and blinds. Rebuys and resets work as in blackjack. Chips reset when the room closes.
- **The mechanic [Andy]:** the winner of a hand may do one of three things:
  - **add** a new rule
  - **change** an existing rule
  - **reset**, clearing all house rules back to plain Hold'em
- **How a rule gets in [Proposed]:**
  1. The winner types or says the rule, e.g. "Kings don't count."
  2. The AI turns it into a change in the rule format. "Kings don't count" becomes: kings are dead cards and can't be used in a hand.
  3. The engine checks the change, and the table sees it in plain words: "New rule: kings can't be used as part of your hand."
  4. The rule applies from the next hand. Active rules stay listed on every screen.
- **Rules the engine can't enforce [Proposed]:** some fun rules won't fit the format ("you must say 'nice hand' before folding"). Rather than refusing, the AI says it can't enforce that one and offers to add it as a **table rule**: shown on screen, kept by the players on the honor system, never checked by the engine. That keeps the game fun without letting free-form text into the engine.
- **The host can veto** any rule, as a guard against rules that would stall the game.
- Rules made during play can be saved as a rule set and shared like any other.

### 6.6 AI setup [Andy: in v1; Proposed: the flow]

1. The host names the game: "We play President" (or Asshole, or Scum).
2. The AI recognizes it as one of the three supported games and asks about the common variants, a few at a time, as tappable choices with sensible defaults.
3. The AI produces a rule set in the rule format. The engine checks it, and the host gets a plain-language summary to confirm.
4. Anything the format can't express, the AI says so plainly ("I can't do that one yet") rather than quietly approximating. Unsupported games get the same answer.
5. The host names and saves the rule set.

AI calls happen on the server. The provider and model are the builder's call (§10).

### 6.7 Testing mode [Andy: in v1; Proposed: two layers]

- **Automatic checks:** the engine plays a few hundred fast games with bots that pick random legal moves, then reports problems in plain words: games that never end, players left with no legal move, running out of cards, contradictory rules. The AI can suggest a fix, which goes back through the same checks.
- **Practice play:** the host plays solo against random bots, with options to see every hand and to step back a move.
- Live poker rule changes get a quick automatic check before they take effect (e.g. making sure a dead-card rule still leaves enough playable cards).

### 6.8 Accounts, sharing, reports and cost control

- **Signing in is only for saving and sharing** [Proposed]. Anyone can host a built-in game or a shared link without an account. Signing in (with Apple or Google) is needed to save, edit, or share a rule set, and to use AI setup (so usage can be capped per account). Guests never sign in.
- **Share links** [Andy: anyone with the link]. Each saved rule set gets a long, unguessable link. Anyone with it can view it and host a game with it. There's no public listing.
- **Opening a shared link and editing it makes your own copy.** The owner's original never changes.
- **Reports** [Proposed]: a "report this game" button stores the report. In v1, Andy can disable a link by hand with an admin flag; there's no review screen.
- **Cost control** [Andy: free for now; Proposed: the limits]:
  - AI setup requires sign-in and has a daily limit per account.
  - Live poker rule changes have a per-room limit (they're short, cheap calls).
  - There's a global monthly spending cap on AI. When it's reached, AI features pause with a friendly message, and the games themselves keep working.
- **Room for a subscription later** [Andy: "Tavlo subscription?"]. Accounts carry a plan field, and limits read from it, so a paid tier can raise limits without redesign. Pricing is out of scope for v1. Because the app is all web, payments could go through a web processor rather than an app store.

## 7. Constraints

- **No downloads for anyone.** Browsers can't announce themselves on a local network, and iOS Safari has no Web Bluetooth. So joining works by QR code or link, not by the app scanning for nearby devices.
- **Ruled out: Android Instant Apps** (Google ended them in December 2025) and **iOS App Clips** (they need a native app and only work on iPhones).
- **Ruled out: running the server on the host's phone.** iOS restricts background servers, and browsers expect secure connections that are awkward to set up on a home network. Everyone connects through the cloud.
- **Stack:** .NET/C#, Angular, Azure (Andy's existing stack).
- **Team:** Andy, solo, spare time [Andy]. The milestone order in §2 is built so each milestone is playable on its own.
- **Name:** Tavlo [Andy]. Andy still needs to check domain availability and run a USPTO trademark search.

## 8. Calls Claude made — check these while reading

- The President rule set in §6.4 and the blackjack defaults.
- Texas Hold'em, no-limit, as the poker base game.
- Honor-system "table rules" for house rules the engine can't enforce, plus a host veto.
- Build order: blackjack → President → poker.
- Sign-in required for AI setup (so it can be rate-limited), and the cost-control limits in §6.8.
- 2–8 players per room. Chips reset when the room closes.

## 9. Open questions

None blocking. Pricing and the subscription design come after v1.

## 10. Left to the builder

- Database choice (Azure SQL or Cosmos DB) and schema.
- AI provider and model, and prompt design for setup and live rules, within §6.5–6.6.
- The exact rule-format schema, as long as it meets §6.3.
- Visual design and card art (original, not copied).
- Hosting layout and scaling (a single SignalR hub vs. Azure SignalR Service).
- The exact numbers for test-run counts, AI limits and the spending cap.
