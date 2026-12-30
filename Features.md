# Hydralum Features

**Hydralum** is a combination of two Among Us mod menus, **Malum Menu** and **Hydra**, bundled together. Press your menu key in game and use **Switch** to jump between the two, or turn on **Dual Menu** (Malum › Config) to have both open at once: Malum's key (`Delete`) toggles Malum and Hydra's key (`Insert`) toggles Hydra. Both keys can be changed in each menu's Config tab. Below is the full feature set of each, organized by tab.

---

## Malum Menu

### Self

- Invisibility (teleports you off the map) — works in the lobby and in games; you look see-through like a ghost on your own screen while it's on
- Disco — your color keeps changing
- NoClip
- Invert Controls
- Murder Myself *(impostor only — kills yourself through the normal host kill check)*
- Speed — a slider for how fast you walk, with Reset to Default
- **Teleport**
  - To Cursor
  - To Player
  - Use SnapTo RPC
  - Teleport to Location — every room on your map
- Hand Animations — moves your pet hand in a pattern, with speed and radius
- Unlock All Achievements
- **Custom Friend Code** *(new account only; hidden until you turn on Show Custom Friend Code Features)*
  - Any characters, case kept, Ctrl+V paste
  - Color presets and hidden / custom `#` numbers
  - Live preview of the code and how it looks in game

### ESP

- **Players**
  - See Player Info
  - See Roles
  - See Friend Code
  - Name Tag Colors
  - See Ghosts
  - See Vanished Phantoms — see a vanished Phantom (half see-through, VANISHED tag); local only
  - Chat Color Tags
  - Reveal Votes
  - Vision Range — a circle showing how far each player can see (blue = crewmate, red = impostor), with an opacity setting
- **Cooldowns**
  - Impostor Kill
  - Guardian Angel Protect
  - Advanced Role Cooldown
- **World**
  - Task Arrows
  - Vent ESP
  - No Shadows
- **Overlay**
  - See Lobby Info
  - Show Ping
  - Show FPS
  - Show Clock
- **Camera**
  - Zoom Out
  - Spectate
  - Freecam
- **Tracers**
  - Hide Tracers in Lobby
  - Crewmates
  - Impostors
  - Ghosts
  - Dead Bodies
  - Color-based
  - Distance-based
- **Minimap**
  - Crewmates
  - Impostors
  - Ghosts
  - Color-based
- **Radar**
  - Show Radar
  - Bodies On Radar
  - Ghosts On Radar
  - Doors On Radar
  - Collapsible — auto-collapses during meetings so it doesn't cover player names (re-openable via the chevron)
  - Right-click the map to teleport
  - Action buttons: Sabo / Fix / Invis / Close (doors)
- **Replay Console**
  - Show Replay
  - Record
  - Clear After Meeting
  - Event filters & per-player focus
  - Markers: Kill / Vent / Report / Shift / GA / Teleport (TP) + movement paths
  - Timeline seek & playback

### Roles

- Set Fake Role
- Set Fake Alive
- Bypass Comms Sabotage — use your role's ability while comms are sabotaged
- **Impostor**
  - Kill Reach
  - Allow Tasks
- **Shapeshifter**
  - No Ss Animation
  - Endless Ss Duration
  - No Ss Cooldown
- **Crewmate**
  - Show Tasks Menu — a window with everyone's tasks, and buttons to complete your own
  - Complete All Tasks
  - Auto Complete Tasks *(does nothing as an Impostor, unless you're host with Allow Tasks on)*
- **Tracker**
  - Endless Tracking
  - No Track Delay
  - No Track Cooldown
  - Track Reach
- **Engineer**
  - Endless Vent Time
  - No Vent Cooldown
- **Scientist**
  - Endless Battery
  - No Vitals Cooldown
- **Detective**
  - Interrogate Reach
  - No Interrogate Cooldown
  - Max Suspect Limit — always up to 4 suspects per case, whatever the lobby setting
  - Auto Body Location — fills in the room where a victim died when you open your notes on them (a hallway shows the nearest room)
- **Influencer**
  - Reach
- **Guardian Angel**
  - Infinite Protection Range
  - Don't Protect Impostors
  - No Protect Cooldown (Host) — protect as often as you like, even a player who is already shielded
- **Judge**
  - Enable Judge Overrule (No Tasks) — overrule without finishing your tasks
  - Judge Immune (Host) — cancels an overrule that would eject you and uses the normal vote result instead
- **Ghost**
  - Fix Sabotages While Dead
  - Vote While Dead (Host) — you have to vote before the last living player does
- **Seeker** *(Hide and Seek)*
  - Always Show Seeker Map
  - Always Show Alert Pings
  - Can Vent As Seeker *(easy for others to detect)*
- **Change Role** — apply any role to yourself

### Level *(hidden by default — turn it on with Config › Show "Level" Tab)*

- Shield Method
- Auto Loop

### Ship

- **Animations**
  - Shields
  - Asteroids
  - Empty Garbage
  - Medbay Scan
  - Enable Med Scan — lets you do a real scan
  - Cams In Use
  - Pet Animation
  - Moonwalk (client-sided)
- **General**
  - Call Meeting
  - Close Meeting
  - Open Meeting
  - Vote During Discussion — vote without waiting for the discussion timer
  - Auto-Report Dead Bodies
  - Auto-Open Doors On Use
- **Sabotage**
  - Reactor
  - Oxygen
  - Lights (+ Unfixable / Disable moving switches)
  - Comms (+ Unfixable)
  - Mushroom Mixup
  - Trigger Spores
  - Show Doors Menu — a window to close or open each door or all of them, or keep spamming it
  - Open Sabotage Map
  - Custom Sabotage Timer (5–999s)
  - Custom O2 Code — pick the 5-digit code on the O2 keypad's note *(only you see it)*
  - Disable Sabotage
  - Auto-Fix Reactor/O2 (last 3s)
  - Sabotage All (with Sabotage All: Pin Doors)
  - Random Sabotage
  - Fix Sabotages
- **Vents**
  - Unlock Vents
  - Vent Network
  - Hide Guide Lines
  - Vent Interaction Range
  - Kick All From Vents
  - Disable Vents (exclude yourself)

### Schizo

> Make a chosen target see fake sabotages and doors that **only they** see.

- Select target(s)
- **Sabotages**
  - Reactor / Meltdown
  - Oxygen
  - Comms
  - Mushroom Mixup
- **Doors**
  - Close a specific room's doors
  - Close All Doors

### Logging

Two pages, switched with the Lobbies / Players buttons next to the tab name.

- **Lobbies**
  - Lobby History — copy a lobby code, join, clear history
- **Players**
  - Player Log — everyone you've met online: name (and earlier names), friend code, PUID, platform, level, detected client, last lobby, when, and how many lobbies you've shared. Copy, clear
  - In This Lobby — while you're in a lobby: player info, Copy Info, Teleport to Player, Copy Avatar, Restore Avatar, Murder
  - **Multi-Target Actions** — hold Ctrl to select multiple, then teleport / copy avatar / murder the selection
- Clear Logs On Startup — on both pages
- **Lobby closing estimate** — "Closes in ~m:ss" beside the room code when you're not the host (lobbies joined from Find Game)

### Chat

- Enable Chat
- Bypass URL Block
- Lower Rate Limits
- Dark Mode Chat
- Show Chat Log — a window that records the chat; pick what's in it (time, color, role, level...) and Export to .txt
- **Textbox**
  - Unlock Extra Characters
  - Unlock Clipboard
  - Add Timestamps to Messages
- **Advanced Chat Tags**
  - Show Tasks (X/Y)
  - Show Votekick Counter
  - Show Friend Code
- **Chat Sender** — send a message as any player, once or as spam

### Outfits

- Save Current Outfit
- **Clone / Steal Outfit** — copy another player's outfit
- **Color Sniper**
  - Enable Color Sniper — takes the color you picked as soon as it's free
  - Only Snipe in Lobby
- **Quick Actions**
  - Show Wardrobe Overlay on Inventory
  - Open Outfits Folder
  - Restore Default
- Saved Presets — equip, overwrite, rename or delete the outfits you saved

### Console

- **Console**
  - Show Console
- **Players**
  - Log Deaths
  - Log Shapeshifts
  - Log Vents
  - Log Tasks
  - Log Joins
  - Log Disconnects
  - Log Guardian Protect
- **Meetings**
  - Log Meetings
  - Log Votes
  - Log Votekicks
  - Log Judge Verdict
- **Game**
  - Log Game State
  - Log Sabotages
  - Log Chat
- **RPC Console**
  - Show RPC Console
  - Log Incoming RPCs
  - Log Outgoing RPCs

### Scripting *(only with the optional `HydralumScripting.dll` add-on installed)*

- **Enable Scripting Console** — opens a window where you write and run C# against the game
- **Settings** — Scale, Opacity, and an Open / Close Keybind (the key only shows or hides the window; nothing runs from a key)
- **Console tab**
  - Code editor with syntax highlighting, line numbers, undo / redo, Ctrl+/ comments, Tab / Ctrl+] indent and both scrollbars
  - Compile & Run (the only way code runs), Save, Stop All, Reset Env, Clear Log, Clear Code
  - Variables you declare are kept between runs; `await Delay(...)` and coroutines run without freezing the game
  - Errors show the script line they came from
  - Pressing Run while another script is still starting queues it instead of refusing
- **Saved tab**
  - Your scripts, stored as `.cs` files in `BepInEx/config/Hydralum/Scripts` (edit them in Notepad and the console picks up the change)
  - Run, Run Checked (tick several and run them together), Load into Console, Save Console Here / as New, Rename, Delete (to the Recycle Bin), Copy Code, New from Clipboard, Open Folder
  - Import .cs / Export .cs with the normal Windows file windows
  - **Library** — browse and download shared scripts; downloads only go into Saved and never run by themselves
  - Built-in Examples you can run, load, or save as your own copy
- **Variables tab** — everything your scripts have declared, with its type and value
- **Help tab** — quick start, the helpers you can use (`Local`, `Players`, `FindPlayer`, `Log`, `Chat`, `Notify`, `Delay`, `Wait`…), editor keys
  - Game RPC List and Cosmetics List (hats, skins, visors, pets, nameplates) — click a row to copy the script line
- Follows Malum's theme and menu opacity; typing in it never moves your character or triggers menu keybinds; panic hides it and stops running scripts

### Host

- **Lobby**
  - Host Lobby Settings — a window with every lobby setting (map, game, role counts/chances and role settings); edits apply together with Apply, also in the middle of a match (except the map). No Options Limits is toggled at the top of it for odd values. Save settings by name and load them back later
  - Show Protect Menu — a window to protect one player or everyone, once or all the time (host)
- **Role Assign**
  - Pick each player's role before the game starts; anyone left on Random is assigned normally
  - Hide and Seek: pick each player as Seeker or Hider — pick more than one Seeker to have several

### Votekick

- **Votekick & Rejoin System** *(rejoining over and over now hits the game's lobby request limit; kept for manual votekicks, Votekick Protection and notifications)*
  - Votekick & Rejoin loop (start / stop)
  - Votekick All (1x)
  - Rejoin Lobby
  - Reset Counts
- **Players (Pick & Votekick)**
  - Per-player votekick with a live vote counter (0/3 → 1/3 → KICK NOW)
- **Options & Protections**
  - Votekick Protection
  - Floating Notifications on Votekick
  - Auto-Rejoin on Disconnect
  - Force Host

### Config

- **Profiles**
  - Config File (New / Load / Save / Delete / Rename)
  - Create Default Profile
  - Open Profiles Folder
  - Auto Load on Startup
- **Config File**
  - Open Config
  - Reload Config
- **Menu**
  - Pop-up Window Scales
  - Keybind Settings — a hotkey for any feature
  - Menu Keybind — the key that opens the menu (Delete at first)
  - Scale — make the menu bigger or smaller
  - Opacity — how see-through the menu is, also applies to every pop-up window
  - Dual Menu — have both menus open at the same time, Malum and Hydra
  - Open on Cursor
  - Streamer Mode — hides both menus and every in-game visual from recordings and streams, while you still see the menus (Windows; borderless or windowed)
  - Keep Subwindows Open
  - Auto-Close Menu on Main Menu
  - Version Warning Popup
  - Wardrobe Overlay on Inventory
- **Account**
  - Free Cosmetics
  - Avoid Penalties
  - Unlock Extra Features
  - Copy Lobby Code on Disconnect
  - Spoof Date to April 1st
  - Unlock FPS — with an FPS Limit you can type
  - Time Format — 12 hour (12hr) or 24 hour (24hr) clock
- **Unload**
  - Eject — closes the menu for good until you restart the game
  - Show "Level" Tab

### Themes

- Menu Font *(both menus)* — Normal, Minecraft, Bubble, Rounded, Sci-Fi, Doodle, or your own .ttf/.otf files (Open Fonts Folder)
- Game Button Text — a window to change the font on the game's own buttons (chat's Send too), and what each one says (only you see it)
- Main Menu — change the game's main menu: background and profile picture (move, resize, rotate), button color, font, words, Clean Look (no ship), floating crewmates, stars
- Custom Color
- Custom Gradient — type how many colors (2–10), then pick each one
- Solid Themes
- RGB Mode
- Gradient presets
- Saved Themes *(shared with Hydra)*

### Info

- About / version
- Show Keybind Info
- Invisible Name — one click for a blank name or your normal one back; shows from the next lobby you join
- Credits & Community

---

## Hydra

### General

- Welcome / disclaimer
- Clear Notifications

### Self

- Become Immortal
- Always Show Task Animations
- No Ladder Cooldown
- No Zipline Cooldown
- Unlimited Meetings
- Update Stats in Freeplay
- Automatically rejoin lobby after game end
- **Avatar Controls**
  - Randomize Avatar
  - Randomize Color
  - Restore Avatar
  - Player Randomizer
- Blocked You — the players who blocked you (friend code + PUID, and their name if they're in your lobby), with Copy. The friends list is refreshed once when you log in

### Troll

- Blackout (Use In Lobby) — freeze everyone on a black screen at game start (modded lobbies)
- Queue Lobby Crash
- Auto Trigger Spores
- Disable Security Cameras
- Make Everyone Immortal
- Copy Random Player — copies someone's look
- Glitterbomb
- Kick All Players
- Trigger All Spores (exclude yourself)
- Deplete HnS Timer — runs the Hide and Seek timer down
- **Vent Teleport**
  - Teleport Flooder — keeps sending the picked players to vents
  - Teleport to Vent — sends everyone to the vent you pick
  - Teleport to Random Vent — sends everyone
- Room Lock/Block — pick a room; Lock keeps the chosen players inside (sends them back to the room's vent), Block keeps them out (sends them to the nearest vent outside). Pick players right there (Ctrl+click for more than one) or everyone
- Door Troller — keeps locking and unlocking doors, with a delay slider
- Auto Expose Impostors — on murder, shapeshift or phantom
- **Host-Authoritative** *(modded lobbies only)*
  - Disable Zipline
  - Disable Spore Triggers
  - Spam Influencer Cues
  - Custom Lobby Expiration timer

### Host

- Cancel Start — during the start countdown the Start button becomes "Cancel: N" and stops the start for everyone
- Be able to ban players mid-game
- Disable Vent Clean
- Disable Close Doors
- Use Flipped Skeld Map
- Extend Lobby Timer *(on by default — accepts the lobby-time extension automatically)*
- Fake Shapeshift Bubble (works as non-host in modded lobbies)
- Block Low Levels — kicks players under the level you pick, right away or only once the lobby has a number of players (low levels already in stay)
- Force Start Game
- Disable Game End *(if an ejection should end the game, players who don't have this on can get stuck on a black screen)*
- Revive — brings you back to life
- Invisible All Players
- Kill Everyone
- Kill All Crewmates / Kill All Impostors *(only kills players who are still alive; includes you if you're on that team)*
- Kill Everyone (In Lobby) *(clients can't see the body/ghost)*
- Force Crewmate Victory *(Hide and Seek aware; leaves Disable Game End as you set it)*
- Force Imposter Victory
- Boom 480
- Boom 480 Buffed
- **Map Spawner**
  - Spawn Map — the map you pick, also x100
  - Despawn Map
  - Spawn Lobby
  - Despawn Lobby
  - Clear All
- **Meeting Controls**
  - Disable Meetings
  - Vote Immune — you can't be ejected by votes or by a Judge's overrule
  - Spam Report Bodies
  - Spam Votes
  - Close Meeting
- Platform Troller (Airship only) — keeps snapping the moving platform between sides so nobody can ride it, with a flip delay slider
- **Shapeshift Controls**
  - Who: everyone, or picked players (Ctrl+click for more than one; nobody picked = you)
  - Into: a random player, Shuffle (each becomes someone different), or a specific player
  - Shapeshift / Revert, with optional Skip Animation
  - Shapeshift Spam — the picked players keep turning into different random players every 0.1s; turning it off changes them back
- **Color Controls**
  - Change Colors — everyone gets the color you pick
  - Disco Party — the picked players keep changing color, with a delay slider
  - Schizo Colors — each client sees a different set of colors

### Dummies *(host only)*

> Spawn copies of players that everyone in the lobby can see.

- **Spawning**
  - Copy of: you, any player, or Everyone (each dummy copies the next player)
  - Amount, Spawn Dummy, Despawn All
  - Discreet spawning (spawns off the map)
  - Random Looks — copies of you, each with its own random color and clothes (Formation, Pattern and Surround All too), with a Wait per dummy slider (0-250 ms; too low and some match on phones)
- **Movement**
  - Wander, Follow (+ Delay Follow), Copy, Swarm, Chase, Surround All, Do Tasks, Control (walk a dummy with your movement keys)
  - Formation — Circle, Heart, Line, Cross, Grid, Text (still or scrolling) and Custom shapes (your own JSON files in `BepInEx/config/Hydra/Shapes`), with spacing, rotation, spin and pulse
  - Pattern — hand patterns with speed, size and auto-cycle
  - Gather (walk), Bring (instant), Vent
- **Actions** — Vanish / Appear, for one dummy or all of them
- **Buggy Dummy** *(can break the game for others)*
  - No-Body Kill — kills a player and leaves no body
  - Report Nearest Body, Call Meeting

### Roles

- Apply Role (to yourself)
- No Sabotage Cooldown
- Allow Sabotaging In Vents As Imposter
- Move In Vents
- **Phantom**
  - Endless Vanish Duration
  - No Vanish Cooldown
- **No Kill Checks**
  - Kill Ghosts (Host)
  - Kill Other Impostors
  - Kill Vented Players (Host)
  - Kill While Vanished
  - No Kill Cooldown (Host)

### Players

- **Per-Player Actions**
  - Player info shows the platform name for Xbox, PlayStation and Switch players (PC and phone players don't send one)
  - Copy Info
  - Spectate
  - Pet Player
  - Follow
  - Jail Vent — keeps sending them to a vent on a timer (0.1–5s delay), in a random room or one you pick; also works on multi-selected players
  - Immortal
  - Teleport (to player / all to player)
  - Murder
  - Telekill
  - Copy Avatar
  - Report Body
  - Kick Player
  - Teleport to Vent
  - Whisper
- **Host-Only Features**
  - Disco Mode
  - Infinite Role Cooldown — keeps the target's role ability on cooldown
  - Auto Report Bodies As — every new body gets reported by the player you pick *(pick yourself to use it without host)*
  - Force Meeting As
  - Kill (In Lobby) *(clients can't see the body/ghost)*
  - Force All Votes To
  - Eject
  - Frame Shapeshift
  - Frame for Killing All
  - Flood Player with Tasks
  - Clear Tasks
  - Revive Player
  - Give Noclip
  - Invisible
- **Game Options Modifier**
  - Blind
  - Fullbright
  - Slow Speed
  - Super Speed
  - Freeze (Host)
  - Reset to Defaults
  - Set Color
  - Set Level — slider, or type any level *(on official servers: host only, after the game has started)*
- **Multi-Target Actions** — hold Ctrl to select multiple, then murder, kick, eject, jail, teleport, disco, make immortal, or change their options and color together

### Visual

- Show Guardian Angel Protections
- Skip Seeker Animation
- Skip Shhh Animation
- Use more accurate disconnection reasons

### Protections

- Anti Kick
- Anti Overload
- Block invalid game data message types
- Block large game messages
- Block position updates from server
- Block unauthorized system updates
- Bypass disconnection penalties
- Bypass ratelimits for Shapeshift RPC
- Force enable DTLS to encrypt network data
- Gets you out of a round that starts but stays on a black screen (always on)
- Protect against ReportDeadBody lobby crash exploit
- Protect against VotingComplete overloads
- Protect against host-only RPC kick exploit
- Protect against votekicks as host
- Use hardened packed int deserializer

### Anticheat

- Enable Hydra Anticheat
- Block Door Close During Meeting
- RPCs that should be checked by the anticheat — includes kill, protect, shapeshift and vanish requests, host-only RPCs, pets and quick chat
- Everything it detects is added to the Blacklist automatically
- When a cheater is detected (punishment)
- Send notification
- Discard RPC
- VANISHED tag (Host) — shown above a player whose vanish the anticheat rejected, because everyone else still sees them as invisible

### Blacklist

- **Auto-Flag** — auto-detect players sending invalid / modded RPCs
- Flag Spoofed Platform Data
- Flag Illegal Cosmetics — one notification per player and item in each lobby
- Flag Sabotage During Meeting
- Auto-Kick Flagged
- Flag / Unflag players manually
- "Flagged" tag shown above flagged players
- Persistent blacklist (saved by PUID / Friend Code)
- **Whitelist** — whitelisted players are left alone by the anticheat, Auto-Kick Flagged, Anti-Bot and Block Low Levels
  - Add players by friend code, or pick them from the lobby list
  - White "Whitelisted" tag shown above their name
- Open Blacklist Folder / Open Whitelist Folder (the same folder)

### Anti-Bot *(hidden by default — bots are no longer a problem; turn it on with Config › Enable Anti-Bot Tab)*

- Block meetings at match start
- Kick bots in lobby (host) — bans players on the Bot List
- Expose Bots In Lobby (non-host) — names detected bots in chat so the host can kick them
- Update Bot List
- Recorded Players (mark as bot / un-bot) and Custom Bots

### Spoofer

- **Version Spoofer**
  - Enable Version Spoofing
  - Use Modded Protocol 25+
  - Mod Registration Spoofer (None / EHR / Town of Next / Super New Roles)
- **Level Spoofer**
  - Enabled
  - Type a level / Set
  - Send Level Update
- **Platform Spoofer**
  - Enable Platform Spoofing — includes Unknown, which other menus will flag as spoofed
- Spoof BetterAmongUs User — BetterAmongUs players see you as a verified BetterAmongUs user

### Themes

- Menu Font *(both menus)* — Normal, Minecraft, Bubble, Rounded, Sci-Fi, Doodle, or your own .ttf/.otf files (Open Fonts Folder)
- Custom Color
- Custom Gradient — type how many colors (2–10), then pick each one
- Solid Themes
- RGB Mode
- Saved Themes *(shared with Malum)*

### Config

- Disable Notifications
- Open on Cursor
- Menu Keybind (Hydra's own key, default `Insert`; used with Dual Menu)
- Enable Anti-Bot Tab
- Config File (New / Load / Save / Delete / Rename)
- Open Config Folder
- Eject

### Chat

- **Hydralum Chat** — one global chat room for everyone running Hydralum
  - Uses your Among Us name and color; times shown in your local time
  - Messages disappear after 12 hours; one message every 5 seconds
  - Enable Notifications — pops up new messages while the Chat tab is closed
  - Translate — click it next to a message to see it in your language (17 to pick from)

### AI

- Ask an AI anything and get a short answer (100 characters at most); it also knows what the menus have and where, remembers your last 3 messages, and keeps the chat for 12 hours, also when you restart
- Dumb AI — it gives dumb answers instead
- One message every 5 seconds, 50 a day, up to 150 characters each; shows how many you have left and when they reset

### Info

- About / version
- Open Discord
- Open GitHub
- Invisible Name — one click for a blank name or your normal one back; shows from the next lobby you join
