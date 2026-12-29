# Refined Bodies: the guide

Open **Figure** in the barber or character creator to pick Game, Refined, Slender, Athletic, Strong or Sturdy. Adjust 15 sliders across Torso, Arms, Head and Legs. Arms and Neck change thickness. Arm length makes the arms up to 10 percent shorter or longer, Neck length moves the head up or down. **0** is the game's size for that part. **Reset** selects Game.

Watch your character and the three drawings in the tab while you edit. The drawings show the proportions on a plain model from three sides.

**New body model** in the same tab switches between the new body and the game's. It is on by default. After you pick a preset, in the creator or at the barber, the new body goes back on.

**New face** gives eleven of the game's 25 faces a finer version: numbers 1, 2, 3, 4, 5, 6, 8, 9, 13, 17 and 24 in the game's list. They are the same faces, so the pictures in the game's list stay as they are. A character with one of these wears the finer version by default, and the switch brings the game's back. Every other face stays the game's: for those the switch is closed. Pick another face and ours goes, pick one of these again and it returns.

**Light under the skin** lets sunlight sink into the skin: soft edges between light and shade, and a warm glow through ears and fingers. It is on by default. The faces of the game have the soft edges too, so that every face matches its neck; villagers and other people with the same faces get them as well. `/figure skinlight off` or `strong` changes it for your character's new body and new face. To switch it off everywhere on your PC, use Settings > Graphics > Light under the skin in Kiln, then start the game again.

The hairstyles and beards in this package replace the game's own models: pick them as always.

In the barber, **Keep this figure** saves immediately, even if you cancel afterwards. You can also use the game's Apply when it appears after a change such as a haircut. Cancel discards edits since the last save. In the creator, finish making the character to save.

## Chat

| Command | Effect |
|---|---|
| `/figure` | Select Refined |
| `/figure strong` | Select a figure by name |
| `/figure waist -40` | Set one part from -100 to 100 |
| `/figure neckLength -40` or `/figure neck length -40` | Shorten the neck |
| `/figure arm length 50` | Make the arms 5 percent longer |
| `/figure game` | Select Game: the game's proportions |
| `/figure body on` or `/figure body off` | The new body model or the game's |
| `/figure face on` or `/figure face off` | The new version of your face or the game's |
| `/figure skinlight off`, `on` or `strong` | No light under the skin, the usual one, or softer edges between light and shade |
| `/figure off` | The game's own body and face: their models and the proportions |

Without the mod you see the game's body and face again. Kiln keeps the proportions, so use `/figure off` before removing the mod to bring those back too.

## Playing together

Use [Kiln](https://frostdev.io/kiln) 0.2.0-dev.33.42 and install Refined Bodies on the host or server too. The body models are part of the mod, so every player on the server needs it.

By default, a character with no figure choice and no existing bone sizes gets Refined once when joining. Choose Game to keep the original figure. Server owners can turn off `NewFigureForEverybody` in `kiln/config/refined-bodies-server.json`. `NewBodyForEverybody` and `NewFaceForEverybody` do the same for the new body model and the new face. A character that still wears the Refined figure of an earlier version unchanged gets today's. Sizes you set yourself stay.

Made by Felup under the MIT license. [Credits](../CREDITS.md)
