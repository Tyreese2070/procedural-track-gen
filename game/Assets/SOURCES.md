# Where these files come from

**Textures and skies:** [Poly Haven](https://polyhaven.com), public domain (CC0).

| File | Original |
|---|---|
| textures/asphalt | asphalt_pit_lane |
| textures/grass | leafy_grass |
| textures/gravel | gravel_floor_02 |
| textures/concrete | concrete_wall_008 |
| textures/forest_floor | forest_leaves_02 |
| skies/midday | kloofendal_48d_partly_cloudy_puresky |
| skies/evening | lonely_road_afternoon_puresky |
| skies/overcast | kloofendal_overcast_puresky |

The skies had their sun dimmed by `tools/blender/prepare_skies.py`, because the game adds its own sunlight.

`textures/sand_*` is aerial_beach_01, from Poly Haven (CC0).

**Plants**, also from Poly Haven (CC0), photographed from 32 directions by `tools/blender/photograph_plants.py` and `photograph_grass.py`:

| File | Original |
|---|---|
| plants/fir_a, fir_b | fir_tree_01 |
| plants/young_fir_a, young_fir_b | fir_sapling_medium |
| plants/broadleaf_a | jacaranda_tree |
| plants/broadleaf_b | island_tree_01 |
| plants/broadleaf_c | tree_small_02 |
| plants/bush_a, bush_b | searsia_lucida |
| plants/grass | grass_medium_01 |

**Signs:** drawn by `tools/make_signs.py`. All the brands are made up.

**Car:** our own Blender model, exported by `tools/blender/export_car.py`. The team and brand names on it are made up.

These files are stored with Git LFS. Run `git lfs install` once, then `git lfs pull`, if they show up as tiny text files.
