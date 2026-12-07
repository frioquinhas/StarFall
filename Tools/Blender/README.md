# Blender ship hulls

`build_ships.py` builds the ship hulls from code (original designs) and writes
`Assets/Starfall/Resources/Ships/{Galeao,Chalupa,Bote}.fbx`.

    pip install bpy            # Blender as a Python module (5.3 works)
    python Tools/Blender/build_ships.py Assets/Starfall/Resources/Ships
    python Tools/Blender/render_preview.py out/Galeao.blend preview.png q   # views: q, stern, side, deck

Rules the models must keep so gameplay still fits (`ShipBuilder.cs`):
- Design units, hull length L = 14, bow at -Z, Y up, deck at `Lift(t)`.
- Stern castle footprint z 4.05..6.75, |x| < 1.25, walkable roof at y = 1.71.
- Material slots named `SF_Wood, SF_Deck, SF_Dark, SF_Brass, SF_Iron, SF_Stripe, SF_Window, SF_Lantern, SF_Caulk`;
  `ShipBuilder.AttachHull` swaps them for the game's HDRP materials by name.
- `ShipBuilder.HullAsset` holds the expected z length and centre of each model (used to fix scale and bow direction).
- Masts, sails, rigging, guns, helm, davits, keel crystal and flames stay procedural.
