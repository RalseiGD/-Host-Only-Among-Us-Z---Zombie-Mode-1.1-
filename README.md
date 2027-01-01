AMONG US Z - ZOMBIE MODE (v1.1.2)

Zombie infection mod for Among Us. Only the host needs to install it.
Unofficial mod, not affiliated with Innersloth.


CONTENTS
 1. Overview
 2. Requirements and installation
 3. What each player sees
 4. Controls
 5. How to play
 6. Optional mechanics
 7. Campaign
 8. Menu and settings
 9. Visual effects
10. Sound
11. Languages
12. Building from source
13. Troubleshooting and error log


1. OVERVIEW

Every player starts as a police officer. When the head start ends, one or more
turn into zombies and infect the others by staying close to them. There are no
meetings or body reports. Police and zombies compete against the clock, the tasks,
waiting for the evacuation or curing all the infected players depending on the settings.


2. REQUIREMENTS AND INSTALLATION

Requirements:
- Among Us for Windows (Steam version).
- BepInEx 6 IL2CPP x86: https://builds.bepinex.dev/projects/bepinex_be

Steps:
 1. Install BepInEx into the Among Us folder, if it is not installed yet.
 2. Launch the game once and close it. The first launch may take a while.
 3. Copy ZombieInfectionMod.dll into Among Us\BepInEx\plugins\
 4. Launch the game and press F8 or Insert to open the menu.


3. WHAT EACH PLAYER SEES

Without the mod (vanilla guests):
- They can join and play a full match.
- They see the color and outfit changes, and receive notices in their own name.
- The host can send the rules to the chat, in a short or detailed version.

With the mod (host or guest):
- They also see and hear the local effects: atmosphere, weather, sounds,
  on-screen panel, colored name tags and ending scenes.

Only the host can change the match rules.


4. CONTROLS

F8 / Insert   Open or close the mod menu
F1            Show or hide the help panel
F3            Show or hide the on-screen panel


5. HOW TO PLAY

Start
- Survivors wear the police outfit.
- After the head start, the zombies appear (1 to 5): green, with no outfit and a
  broken visor.

Infection
- A police officer is infected if a zombie stays close for the required contact
  time. Walls and vents protect you.

Police victory (depending on the enabled objectives)
- Tasks: the surviving police complete all of their tasks.
- Time: at least one police officer is left when the clock reaches zero.
- Extraction (Polus only): a police officer must be at the Dropship when the
  clock reaches zero.

Zombie victory
- Infect the survivors or prevent the objective from being completed.

Ending
- The end screen shows the winning side and displays each player wearing their
  side's outfit.

Default values: 300 s round, 10 s head start, 1 zombie, 1.0 m infection distance
and 1.0 s contact time.


6. OPTIONAL MECHANICS

Second chance
  The first infected player becomes police again after infecting someone. They
  get a configurable immunity period (0 to 10 s).

Knife (Captain)
  A player who finishes their tasks receives a single-use knife to kill a zombie.
  1 to 5 knives per match, one per player.

Ghost curse
  A dead zombie can curse a police officer, who transforms after an incubation
  period. Incubation, contact time, range and number of uses (1 to 3) can be
  adjusted. The player who killed the ghost can be protected from it.

Hidden infection
  The first zombie starts as a secret carrier who looks like police. You can
  adjust the carrier time, the wait before they can infect, the incubation of
  their victims and the contact time.

Cure mode (MIRA HQ only)
  A player obtains the cure by staying in MedBay and turns zombies back into
  police by approaching them. The cure needs to recharge. The police win if no
  zombies are left.

Rescue call (with extraction)
  A randomly chosen police officer must stay in Communications for 3 s before the
  deadline. If nobody does, 60 s are added to the timer.

Random doors (Skeld only)
  Random rooms are closed at set intervals (1 to 7 zones).

Zombie settings
- Reduced vision (25% to 100%).
- Reduced speed (down to 0.75x), with a final frenzy in which they return to
  normal speed.

Base game roles
- Game default.
- All crewmates: no impostors or sabotage.
- All engineers: everyone can use vents.
- Half and half: half of the players can use vents.


7. CAMPAIGN

Three chapters that keep the host's settings and change the objective. A score of
police and zombie victories is recorded.

Chapter 1, The Outbreak (Skeld)
  At least one healthy police officer must remain until time runs out.

Chapter 2, Evacuation (Polus)
  The police must be at the Dropship when time runs out.

Chapter 3, The Cure (MIRA HQ)
  The police must cure every zombie.


8. MENU AND SETTINGS

Play
  Quick presets (Quick, Classic, Chaos), duration, head start, number of zombies,
  forced start, sending the rules to the chat and Freeplay testing tools (start a
  test, force a storm, preview the extraction, evacuation and victory scenes).

Rules
  Infection, speed, vision, optional mechanics, roles and doors.

Goal
  Victory conditions, extraction, rescue call, campaign and cure mode.

Players
  Choosing the first zombie (alpha): random, by turns or marked manually. In
  Freeplay it allows infecting, curing and cursing for testing.

Visuals
  Individual switch for each effect.

Options
  Mod volume, menu opacity, hidden names, three settings profiles and advanced
  network options (grouped notices, interval between messages and message
  length), useful if the server kicks the host.

Settings are saved automatically to
BepInEx\config\local.zombieinfection.cfg


9. VISUAL EFFECTS

All effects are local and can be turned off.

Characters and blood
  Colored name tags, zombie aura, blood, footprints and blood on the visor.

Atmosphere
  Floating spores, camera blur, dark edges, red tint and pulse, last-minute
  alarm.

Weather
  Thunderstorms with lightning, fog on Polus, visible breath and raindrops on the
  lens.

Screen
  Bloom, color filter, VHS filter with recording light and blood on the camera.

Scenes
  Round intro, helicopter extraction and zombie victory.

Sensory aid
  Keen hearing: zombies see waves pointing to nearby footsteps and doors.


10. SOUND

- Background music during the final stretch.
- Heartbeat based on how close a zombie is or how far the incubation has gone.
- Growls from nearby zombies, muffled behind walls.
- Bite, roar, thunder, rain and helicopter rotor.
- Radio warning before the rescue, walkie-talkie click when you reunite with
  another police officer and static when you are alone.


11. LANGUAGES

English, Español, Português, Français, Italiano. The language can be changed with
the button in the top corner of the menu.


12. BUILDING FROM SOURCE

Requirements: .NET 6 SDK or later, and Among Us with BepInEx launched at least
once (this generates the BepInEx\interop folder).

 1. Edit the GameDir tag in ZombieInfectionMod.csproj with your local game path.
 2. Make sure the audio and image files listed in the .csproj are in the project
    folder.
 3. Run: dotnet build -c Release
 4. Copy the resulting DLL into Among Us\BepInEx\plugins\


13. TROUBLESHOOTING AND ERROR LOG

Errors are written to Among Us\BepInEx\LogOutput.log. When reporting a problem,
attach that file and mention the game version, the map and the settings used.

An Among Us update may stop the mod from working until a compatible version is
released.
