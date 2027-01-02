# Changes

## 1.1.1

Needs Kiln 0.2.0-dev.33.46 (or 1.0.3-beta.1) or newer, on the server and for every player.

- **Reworked 4-tab Character Creator & Barber UI:** split into **Body**, **Tune**, **Sculpt**, and **Face** tabs with clean transparent icons, preset shortcuts, and live preview.
- **Six lower-body contour sliders (`R3D`):** **Glute Size**, **Glute Lift**, **Glute Separation**, **Glute Roundness**, **Glute–Thigh Curve**, and **Hip Width**, engineered for a smooth convex dome and seamless hip-to-thigh curve across every LOD.
- **In-game Face Sculpting (`Face` tab & `/face`):** 34 live facial sliders (brow, eyes, nose, cheeks, lips, jaw, chin, ears) with 6 presets per sex and dedicated Eyes/Head camera views, saved per character and synced in multiplayer.
- **Smart armor anti-clipping (`/figure armorfit auto|off`):** automatically tucks soft tissue under incompatible chest and leg armor while leaving tailored `:body-bones` / `*-body-bones` add-on sets at full shape.
- **Multi-rig contour mirroring:** supports add-ons with multiple `*-body-bones` sets (such as the 21-set Vanity Collection).
- **Tucked hood hair fix:** fixed `hair_dread_braids_long_back_hood` and `hair_mohawk_dreads_long_back_hood` poking through the back of hoods.
- **Companion add-ons:** updated **Nude Add-on (`1.1.1`, 18+)** synced to the six lower-body sliders, and added **Vanity Collection (`1.0.0`, 18+)** (21 complete 5-piece cosmetic sets, 105 pieces, 250 cloth strands).

## 1.1.0

Needs Kiln 0.2.0-dev.33.46 (or 1.0.3-beta.1) or newer, on the server and for every player.

- **Soft-tissue contour sliders and subtle spring physics:** new **Contours** page under **Figure** (and `/figure` chat commands) with breast size, breast lift, breast spacing, and glutes sliders that scale naturally with bilateral separation and subtle spring motion while moving. Values are saved with the character, synced to other players, and mirrored to compatible add-ons sharing the `body-bones` rig.
- **Main menu display:** your Refined body, face, and figure now appear on the main menu character list.
- **New hands for both bodies:** fuller fingers on the female body, a cleaner thumb curve on both, and full detail on the right hand matching the left.
- **New feet for both bodies:** longer, natural toes and smooth nails that no longer crumple at low foot-slider values.
- **Finer 4K skin on both bodies and all 25 faces:** subtle veins, subsurface blood variation at knuckles, cheeks, nose, and ears, plus fine skin and lip detail.
- **Face no. 24 fix:** the hidden rim of the eyeball no longer pokes through the outer corner of the eye.
- **Clothed chest & crouch fixes:** fixed a gap at the hem of the female top at distance while crouching, and smoothed clothed bra bone weights to prevent mesh folding across breast slider sizes.
- **Optional Nude Add-on (1.1.0):** available separately as an optional file on Nexus Mods (18+), providing full bare female and male bodies with 4K skin, full contour sliders, spring physics, live character creator preview, and per-character `/nude on|off` toggling.

## 1.0.2

- Her neck is smooth now, without the ridge below the jaw.
- The line across her ribs, just below her top, is gone.
- Face no. 3 has bigger eyes now, as in the original game.
- The barber's Reset button takes back a picked figure reliably.

## 1.0.1

Faces no. 1, 9 and 21 (three men) have bigger eyes now, as in the original game. They were too small before.

## 1.0.0

The first public version. Needs Kiln 0.2.0-dev.33.43 or newer, on the server and for every player.

- New bodies for women and men with 4K skin, new hands and the game's underwear in high resolution.
- Finer versions of all 25 faces in the game's list.
- New models for all 39 hairstyles and all 13 beards of the game. Long loose and braided hair hangs, swings and flows strand by strand; buns, ponytails and short hair move with the game's own springs.
- Light under the skin (subsurface scattering), also on the faces the game made.
- The Figure page in the character creator and at the barber: six figures and 15 sliders. Armor follows.
- Detail on the same page: the new body and face, only one of them, or the game's own. It shows at once, and the barber's Reset takes it back too.
- `/figure` in chat for all of it.
- Server settings for what new characters get.
