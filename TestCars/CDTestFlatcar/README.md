# CD Test Flatcar

A throwaway CCL flatcar for testing locomotive parts cargoes on a modded carrier.

It can carry all six vanilla parts and uses solid color blocks to identify them:

* TrainPartsDE2: red
* TrainPartsDE6: orange
* TrainPartsDH4: yellow
* TrainPartsDM3: green
* TrainPartsS060: blue
* TrainPartsS282A: magenta
* Custom GT26 (Bulb) parts: white
* Custom GT26 (Frog) parts: cyan

The two custom cargoes cover different cases:

* **Bulb** only specifies this flatcar as loadable, so the normal GT26 model should show on the vanilla one.
* **Frog** also lists the vanilla flatcar as loadable, so its cyan crate should also show there.

## Editing

`UnityProject` requires two packages that aren't checked in, so before opening the project, import:

* `CarCreator.unitypackage` from the [CCL release](https://github.com/derail-valley-modding/custom-car-loader/releases)
* `CargoCreator.unitypackage` from the [Custom Cargo release](https://github.com/WhistleWiz/dv-custom-cargo/releases)
  (2.1.0 is the latest that includes it)

The car lives in `Assets/_CCL_CARS/CD Test Flatcar`, the crates in its `Cargo/` folder. Export with the
**Export Pack** button on `CDTestFlatcar_pack.asset`, then copy the result back into `Mod/`.

`Mod/cargo.json` (Bulb) is written by hand and should be kept as-is. `Mod/FrogParts` is exported from
`FrogParts/FrogParts.asset`: press its **Export** button, then copy `cargo.json` and `model_bundle` out of the zip
it creates and delete the zip.