# Refined Bodies

![Refined Bodies: high resolution bodies, faces and hair for Enshrouded, a Kiln mod. A thin golden line runs through a portrait: the game's original on one side, the new model on the other.](docs/media/nexus_banner_1920x480.png)

**High resolution bodies, faces and hair for the characters of Enshrouded**, as a [Kiln](https://github.com/Kiln-Team/kiln) mod.

**Not released yet.** The first version comes out on Nexus Mods and here.

[Guide](docs/GUIDE.md) · [Installing](#installing) · [Changes](CHANGELOG.md) · [Get Kiln](https://frostdev.io/kiln) · [Kiln Discord](https://discord.gg/7pjr8SMTfU)

![A golden line sweeps over her face, his face and their hair and turns the game's original into the new model.](docs/media/title.gif)

You spend a hundred hours with one character. Refined Bodies gives them a closer look.

It is still the character you made: the same face, the same hairstyle, the same colors. But the skin has pores, the hands have knuckles, the hair swings when you run, and in a low sun the light shines through the edge of an ear.

## Keep your character

You don't have to make a new one. Install the mod and load your world: your character wears the new body, and the new face if theirs is one of the eleven. Every part can be switched back to the game's.

## What is inside

<table>
<tr>
<td width="50%" valign="top">
<img src="docs/media/bodies.gif" width="100%" alt="A woman and a man in the game's underwear. The line turns the original bodies into the new ones.">
<br><b>New bodies.</b> One for women, one for men, with 4K skin. The underwear is the game's, made anew in the same resolution.
</td>
<td width="50%" valign="top">
<img src="docs/media/hands.gif" width="100%" alt="A raised hand turns slowly. The new one has knuckles, nails and fine lines.">
<br><b>Hands.</b> Real knuckles, real nails, a thumb that sits right.
</td>
</tr>
<tr>
<td width="50%" valign="top">
<img src="docs/media/face.gif" width="100%" alt="Her face, half original and half new.">
<br><b>Eleven faces.</b> Five women and six men of the game's 25, in the same place of the list: numbers 1, 2, 3, 4, 5, 6, 8, 9, 13, 17 and 24.
</td>
<td width="50%" valign="top">
<img src="docs/media/man.gif" width="100%" alt="His face with a beard, half original and half new.">
<br><b>The same people.</b> Finer eyes, lips, ears and lashes. The other faces stay as the game made them.
</td>
</tr>
<tr>
<td width="50%" valign="top">
<img src="docs/media/skin-light.gif" width="100%" alt="A light moves around her nose and cheek. The edge of the shadow is soft and warm.">
<br><b>Light under the skin.</b> Real skin lets a little light in: subsurface scattering, through Kiln. Shadows get a soft, warm edge.
</td>
<td width="50%" valign="top">
<img src="docs/media/ear-light.gif" width="100%" alt="The sun comes up behind an ear, and the ear glows red.">
<br><b>Ears and fingers glow</b> when the sun stands behind them. Villagers and everybody else with one of the game's faces get the soft edges too.
</td>
</tr>
<tr>
<td width="50%" valign="top">
<img src="docs/media/ponytail.gif" width="100%" alt="A woman runs, her ponytail swings.">
<br><b>Hair that moves.</b> New models for all 39 hairstyles. Ponytails, braids, dreads and loose strands swing further and softer.
</td>
<td width="50%" valign="top">
<img src="docs/media/curls.gif" width="100%" alt="Long curls bounce with each step.">
<br><b>In every color of the game.</b> All 13 beards are new too. Pick hair and beards as always.
</td>
</tr>
</table>

![The eleven faces side by side](docs/media/faces.jpg)

![All 39 hairstyles](docs/media/hair.jpg)

The films and pictures on this page were rendered using game and mod assets. They are not screenshots. Light, fog and distance in the game make a difference.

## Your figure, your choice

Open **Figure** in the character creator or at the barber. Pick one of six figures and change it with 15 sliders for torso, arms, head and legs. You see every change at once, and your armor follows.

![The six figures: Game, Refined, Slender, Athletic, Strong and Sturdy](docs/media/figures.jpg)

The same works in chat:

```chat
/figure strong
/figure waist -40
/figure skinlight off
/figure off
```

`/figure off` brings back the game's body, face and proportions. All commands are in [the guide](docs/GUIDE.md#chat).

## Installing

You need **Kiln 0.2.0-dev.33.42 or newer**. The server or host and everyone who joins need the same version of Refined Bodies.

- **Players and co-op hosts:** drop the ZIP or the `.kiln` file on the Kiln launcher and press **Play**. The launcher prepares the new models once, which can take a few minutes. The first start of the game takes a little longer too.
- **Dedicated servers:** copy the `.kiln` file into `kiln/mods/` in the server folder and restart the server. Each player installs it too.
- **Server owners:** characters who never chose a figure get Refined, the new body and the new face when they first join. `kiln/config/refined-bodies-server.json` turns each of the three off.

## Good to know

- **Size:** about 750 MB to download, about 1.1 GB unpacked. The new pictures of one character take about 230 MB of graphics memory.
- **Armor:** the game's armor and clothes fit over the new bodies. A few pieces cut it close, and skin can show through in some poses.
- **Hair:** some styles can dip into a shoulder or a collar in fast turns.
- **Removing the mod:** your character goes back to the game's body, face and hair. The sizes from the Figure tab stay. If you want those gone too, type `/figure off` first.

## Building and testing from source

You need the .NET 10 SDK, and Python 3 for one small script. Kiln's SDK and test kit come from the public feed that `nuget.config` names. No game is needed.

- **Test:** `dotnet test tests/Offline -c Release` checks the sliders, the tab, the server's rules and the messages with a simulated game.
- **Get the models:** they are too large for a git repository, so they stay in the package. `python3 tools/from_package.py refined-bodies-X.Y.Z.kiln` takes them out of a released one.
- **Build the package:** `dotnet build -c Release -t:KilnPack -p:KilnPackageOutputPath=dist/`. Without the models you get a small mod with the Figure tab alone.

| folder | what is in it |
| --- | --- |
| `src/` | the code: the tab, the drawing in it, `/figure`, the server's part |
| `data/` | the figures, the sliders, the table of the faces, the small body the tab draws |
| `locales/` | English and German |
| `tests/Offline/` | the tests |
| `tools/` | the script that takes the models out of a package |
| `docs/` | the guide and the pictures of this page |

## Feedback and support

[![Kiln Discord](https://frostdev.io/kiln/discord-banner.png)](https://discord.gg/7pjr8SMTfU)

Which face or hairstyle should come next? Open a wish in this repository's issues, or tell us on the [Kiln Discord](https://discord.gg/7pjr8SMTfU). For a problem, open an issue here, or on Discord go to [#support](https://discord.com/channels/1568454645683195976/1570878082993365042), choose **New Post** and select **Mods**. Put Refined Bodies in the title and add a picture, your Kiln version and the mod's version.

Made somebody you like? Show us. We would love to see them.

[![Support Kiln and our mods on Ko-fi](https://frostdev.io/kiln/support/ko-fi-banner.png)](https://ko-fi.com/frostdev_ops)

Kiln and our mods are free. If they make your Enshrouded better, you can support us on [Ko-fi](https://ko-fi.com/frostdev_ops).

## License and credits

Refined Bodies is under the [MIT license](LICENSE). The bodies started from the [Human Base Meshes](https://www.blender.org/download/demo-files/#assets) by Blender Studio (Dan Ulrich), CC0. More in [CREDITS.md](CREDITS.md). Generative AI assisted with code, models, textures, promotional artwork, and page copy.

Refined Bodies by Felup. An unofficial Enshrouded mod, not affiliated with or endorsed by Keen Games.
