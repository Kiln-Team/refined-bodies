# Refined Bodies: the guide

Open **Figure** in the barber or character creator to pick Original, Refined, Slender, Athletic, Strong or Sturdy. The game's large figure beside the panel shows it on your character.

Torso, Arms, Head and Legs have 15 proportion sliders, and **Contours** adds soft-tissue sliders (breast size, breast lift, breast spacing, and glutes on female characters; glutes on male characters, plus additional sliders when the optional Nude Add-on is installed) with subtle spring motion while moving. Arms and Neck change thickness. Arm length makes the arms up to 10 percent shorter or longer, Neck length moves the head up or down. **0** is the original size of that part. The row below the sliders puts all of them on the page back to the figure you picked. The game's **Reset** at the barber puts the page back to how your character was.

**Detail** on the same page says what of this mod's own models you wear: body and face, only one of them, or none. Each click goes one further. Both are on by default. After you pick a preset, in the creator or at the barber, the body goes back on.

The detailed **face** gives all 25 faces in the game's list a finer version. They are the same faces, so the pictures in the game's list stay as they are. A face that another mod adds with a head of its own stays as it is, and the row says so.

**Light under the skin** lets sunlight sink into the skin: soft edges between light and shade, and a warm glow through ears and fingers. It is on by default. The faces of the game have the soft edges too, so that every face matches its neck; villagers and other people with the same faces get them as well. `/figure skinlight off` or `strong` changes it for your character's detailed body and face. To switch it off everywhere on your PC, use Settings > Graphics > Light under the skin in Kiln, then start the game again.

The hairstyles and beards in this package replace the game's own models: pick them as always. Long loose and braided hair moves strand by strand with a hair solver made for this mod, which every modder can use through Kiln. Buns, ponytails and short hair use the game's own springs.

In the barber, **Keep this figure** saves immediately, even if you cancel afterwards. You can also use the game's Apply when it appears after a change such as a haircut. Cancel discards edits since the last save. In the creator, finish making the character to save.

## Chat

| Command | Effect |
|---|---|
| `/figure` | Select Refined |
| `/figure strong` | Select a figure by name |
| `/figure waist -40` | Set one part from -100 to 100 |
| `/figure neckLength -40` or `/figure neck length -40` | Shorten the neck |
| `/figure arm length 50` | Make the arms 5 percent longer |
| `/figure original` | Select Original: the game's proportions |
| `/figure body on` or `/figure body off` | The detailed body or the game's |
| `/figure face on` or `/figure face off` | The detailed version of your face or the game's |
| `/figure skinlight off`, `on` or `strong` | No light under the skin, the usual one, or softer edges between light and shade |
| `/figure off` | The game's own body and face: their models and the proportions |

Without the mod you see the game's body and face again. Kiln keeps the proportions, so use `/figure off` before removing the mod to bring those back too.

## Playing together

The host or server and every player need [Kiln](https://frostdev.io/kiln) 0.2.0-dev.33.46 (or 1.0.3-beta.1) or newer and the same version of Refined Bodies. The body models are part of the mod, so nobody can leave it out. A server needs about 1.2 GB of free memory for a moment when it starts, while Kiln checks and unpacks the mod.

So far it has been tested in the game on Linux (Proton). It should work the same on Windows, and on servers where other players see your character.

By default, a character with no figure choice and no existing bone sizes gets Refined once when joining. Choose Original to keep the game's figure. Server owners can turn off `NewFigureForEverybody` in `kiln/config/refined-bodies-server.json`. `NewBodyForEverybody` and `NewFaceForEverybody` do the same for the detailed body and the detailed face. A character that still wears the Refined figure of an earlier version unchanged gets today's. Sizes you set yourself stay.

Made by Felup under the MIT license. [Credits](../CREDITS.md)
