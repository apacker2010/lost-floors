# Lost Floors

A multiplayer-to-be VR horror game prototype for Meta Quest, built with WebXR and three.js. You play a gopher lost in endless yellow office halls: find 3 keys and reach the exit while a monster hunts you. The monsters look like starved, twisted gophers: snout, orange front teeth, patchy fur and digging claws.

**Play:** open https://apacker2010.github.io/lost-floors/ in the Quest Browser and tap **Enter VR**. Move by pushing off the floor and walls with your paws (arm-swing), or use the left stick. It also runs on a computer (WASD, mouse, Shift to run, F for the flashlight).

Add `?gore=off` to the link to turn blood off.

The whole game is in `index.html`.

## Sandbox
Walk through the blue SANDBOX door in the lobby. Slap a button on the spawner wall to make crates, Backrooms walls, planks, barrels, balls, monsters or gopher dummies. Grip to grab, let go to throw, A/X while holding deletes. Turn FREEZE on to make things stay exactly where you let go, so you can build towers and bridges and climb them. Builds save automatically on this headset.
Computer: 1-7 spawn, E grab/drop, T throw, R rotate, Q delete, G freeze, K save, L load, C clear.
Death traps (red panel on the spawner wall): SPIKES and SAW are always deadly. CRUSHER and FLAMES fire when someone slaps a RED BUTTON you placed. They kill you (you respawn at the start) and shred gopher and monster dummies. Computer: 8 spikes, 9 saw, 0 crusher, - flames, = button, B presses the buttons.

## Mining
Walk through the MINING door. You start in a huge cave system lit by lanterns, with a headlamp and a pickaxe in your right paw. Swing the pick at ore deposits to break them; the ore flies to you and your wrist shows your haul and cash. Swing at plain rock to dig your own tunnels. Deeper caves have rarer ore: coal, copper, iron, silver, gold, amethyst, ruby and diamond. Climb with your arms like everywhere else. The lift by the start takes you back to the lobby.
Computer: E or click swings, Space jumps, F toggles the headlamp.

## Gun Game
Walk through the green GUN GAME door. You arrive in the mode room, with one gateway each for Gun Game 1v1, 2v2, 3v3 and 4v4, PAINTBALL (free for all) and PAINTBALL TEAMS (teams of 2). Walk through a gateway to teleport to that mode's own server. The PICK A MODE door in the arena brings you back, and the door behind you in the mode room goes to the lobby (computer: 1 to 6 pick a mode, P goes back). Test link: `?look=pick`.

In Gun Game, touch a gun (pistol, revolver, SMG, rifle, LMG, shotgun, sniper) on the wall, then START. Every kill ends the round and everyone gets 10 seconds at their spawn to get ready (you can switch guns then). First team to 5 kills wins. Right trigger shoots, B/Y reloads. For now your teammates and enemies are bots.
Computer: 1-7 guns, Enter start/quit, click shoots, right-click zooms, R reloads.

### Gun shops
Shops on the arena's spawn wall: in Gun Game, GUN SHOP (golf balls) and COIN GUN SHOP (coins from the mines, 100 to 20,000) right of the free guns; in paintball, PAINT GUN SHOP (both) left of the buttons. In the coin rows every more expensive gun is better. Winning a match pays 20 coins. Touch a price tag twice to buy; touch a gun you own to use it. Bought guns are saved on the device. The first seven guns and the standard paint gun stay free.
Computer: stand close and click a price tag twice. 8 switches between bought guns, 3 does the same in paintball. Add `&testgolf` to a link for 20,000 golf balls and 50,000 coins while testing.

### Paintball
Pick free for all or teams of 2 in the mode room, touch 4 to 20 players on the wall, then START. Everyone has two balloons floating above their head. Lose both and you're out until the next round; the last gopher (or pair) left wins. Your teammate can't pop your balloons. Bots fill the empty places. Rounds last at most 4 minutes, then whoever has the most balloons left wins.
Computer: P goes back to the mode room, Z/X/C/V/B player count, Enter start/quit, click shoots, R reloads. Testing links: `?look=paintball` and `?look=paintball2`.

## Tag (infection)
Walk through the light green TAG door. One random player starts as the tagger. Anyone who gets tagged turns green and can tag others too. When everyone is green (or after 2:30) a new round starts with a new random tagger. Climb the tower and platforms with your arms to escape. Touch the board on the fence to pick 4, 6, 8 or 10 players. For now the other players are bots.
Computer: WASD + Shift run, Space jump, walk into someone to tag them, Z/X/C/V player count, Enter new round.

## Deathmatch
Walk through the purple DEATHMATCH door. 60 gophers in two armies of 30 (one in DARK CAMO in the west, one in LIGHT CAMO in the east) parachute onto a big, grey, muddy battlefield (bombed town, bunkers, factory, trenches, craters) with empty paws. Open army chests in the buildings and trenches to get guns and med kits (gold chests have better guns). Everyone has 50 health and every gun does its own damage (`DM_GUNS`). Each army has 2 tanks, 1 helicopter and 3 fighter jets that anyone in it can drive or fly; bots take the empty ones, but one jet always waits for a real player. One missile blows up any person, tank, helicopter or jet it hits, and whoever is inside. Blown up vehicles come back at their base after 10 seconds. A tall wall goes round the map and nobody gets past it. When you die you come back at your base after 10 seconds with a pistol, safe for 3 seconds. The first army with 55 elims wins (20 coins) and a new round starts. Chests fill up again after 75 seconds. Matches start by themselves and bots fill the empty places.
Quest: left stick steers and walks, touch a chest to open it, walk up to a gun to take it (grip next to one to swap), right trigger shoots. When the gun is empty, new mags or bullets (the right kind for your gun) wait on your left side: squeeze the left grip to grab them, bring them to the gun and it loads (B drops a half full mag), A changes gun, hold X for the lobby. The map, health and ammo are on your left wrist. Next to a tank, helicopter or jet, squeeze the grip to get in: left stick drives or flies, look where you want to shoot, trigger fires, right stick goes up and down (helicopter), A gets out. Jet: left stick forward takes off and speeds up, back slows down, and it flies where you look.
Computer: WASD, Space jumps, click shoots, right-click zooms, E opens/takes and gets in or out of a tank, helicopter (Space up, Shift down) or jet (W takes off and speeds up, S slows down, it flies where you look), Q changes gun, R reloads, P lobby. Test link: `?look=deathmatch`.

## Online play (not released yet)
Online is switched off. For testing only, add `?online=1` to the link. Rooms hold 20 players (2 to 8 in Gun Game, 20 in paintball, 60 in Deathmatch). You see other players as gophers; in Tag the first player in a room runs the round and bots fill the empty spots.
Voice chat: you hear players standing near you (within about 22 m), from the direction they're standing. Voice goes through the server, so nobody's internet address is shared. Touch a player's name tag to mute them; the lobby's back wall has a VOICE CHAT on/off switch (M on a computer).
The server is in `server/` (Node + WebSocket). `render.yaml` sets it up on Render's free plan. To release online play for everyone, set `RELEASED = true` in index.html.

### Private codes
The computer in the lobby has a keypad. Type a 4-6 number code (or press NEW for a random one) and press JOIN. Only players who typed the same code end up in your rooms, and the code follows you into every mode. PUBLIC goes back to the open rooms. On a computer: walk up to it and use the number keys, Enter, N and P.
