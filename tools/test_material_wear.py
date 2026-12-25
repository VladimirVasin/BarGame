"""Focused checks for offline Material Maker layers. No Unity or Blender required."""
import unittest

import numpy as np

import local_atlas_wear as atlas
import local_wear
import mineral_wear
import material_wear as wear
import procedural_wear as graphs
import terrain_wear
import interior_wear
import hardware_wear
import textile_wear
import prop_wear
from atlas_kit import PixelCanvas


class HandContactTests(unittest.TestCase):
    def test_pressure_is_local_and_preserves_the_rim(self):
        from world_contact_finishes import chart
        for name, gloss, lighter in [('HandMetal', .43, True), ('HandSwitch', .03, False),
                                      ('HandButton', .67, True)]:
            with self.subTest(name=name):
                image = chart(name, 64, 64)
                edge = np.concatenate([image[0], image[-1], image[:, 0], image[:, -1]])
                self.assertTrue((edge == edge[0]).all())
                self.assertAlmostEqual(edge[0, 3] / 255, gloss, delta=.005)
                self.assertGreater(int(image[32, 32, 3]), edge[0, 3] + 23)
                self.assertEqual(image[32, 32, 2] > edge[0, 2], lighter)
                self.assertFalse(image[..., 1].any())
                self.assertEqual(image[..., 0].any(), name == 'HandMetal')


class PropWearTests(unittest.TestCase):
    def test_toy_charts_are_disjoint_and_face_uvs_stay_inside(self):
        mask = np.zeros((256, 256), int)
        points = [(0,0,0), (1,0,0), (1,.5,0), (0,.5,0)]
        solid = (points, [(0,1,2,3)])
        for role, (x, y, w, h) in prop_wear.TOY_CHARTS.items():
            mask[y:y+h, x:x+w] += 1
            uv = np.array(list(prop_wear.toy_uvs(role, [solid, solid])))
            self.assertEqual(uv.shape, (8, 2))
            self.assertFalse(np.array_equal(uv[:4], uv[4:]))
            self.assertTrue(np.all((uv[:, 0]*256 >= x+3) & (uv[:, 0]*256 <= x+w-3)))
            self.assertTrue(np.all(((1-uv[:, 1])*256 >= y+3) & ((1-uv[:, 1])*256 <= y+h-3)))
        np.testing.assert_array_equal(mask, 1)

    def test_workshop_protects_graphics_and_glass(self):
        v, u = np.mgrid[0:1:36j, 0:1:64j]
        rgb = np.full((*u.shape, 3), 120.)
        gloss = np.full_like(u, .3)
        for role in ("lettering", "signboard", "glass", "lens", "headlight"):
            prop_wear.cobbler(role, u, v, rgb, gloss)
        np.testing.assert_array_equal(rgb, 120.)
        np.testing.assert_array_equal(gloss, .3)
        prop_wear.cobbler("worktop", u, v, rgb, gloss)
        self.assertGreater(rgb.std(), 2.)
        self.assertGreater(gloss.std(), .002)

    def test_rifle_retains_border_and_nicks(self):
        atlas = PixelCanvas(256, 256)
        atlas.rect(0, 0, 256, 256, (221, 221, 221, 255))
        atlas.line(13, 48, 21, 49, (247, 247, 239, 255))
        pixels = np.frombuffer(atlas.pixels, np.uint8).reshape(256, 256, 4)
        old = pixels.copy()
        prop_wear.rifle(atlas)
        changed = np.any(old != pixels, axis=2)
        self.assertFalse(changed[old[..., 0] == 247].any())
        self.assertFalse(changed[:, 124:132].any())
        self.assertTrue(changed[:, :124].any() and changed[:, 132:].any())
        np.testing.assert_array_equal(pixels[..., 3], 255)

    def test_shoe_contact_and_leaf_drying(self):
        slab = np.full((96, 96), 118.)
        bare = prop_wear.shoe_turn(slab, np.zeros_like(slab))
        pressed = prop_wear.shoe_turn(slab, np.full_like(slab, 46.))
        self.assertLess(pressed.mean(), bare.mean())
        self.assertLess(pressed.std(), bare.std())
        leaf = prop_wear.leaf(64)
        self.assertGreater(leaf.std(), 3)
        np.testing.assert_array_equal(leaf, prop_wear.leaf(64))


class TextileWearTests(unittest.TestCase):
    def test_weave_preserves_dye_and_drives_physical_maps(self):
        for name in textile_wear.SHEETS:
            with self.subTest(sheet=name):
                pigment = np.full((256, 256, 3), .5, np.float32)
                response = np.full((256, 256, 4), .5, np.float32)
                mineral_wear.apply(name, pigment, "albedo")
                mineral_wear.apply(name, response, "response")
                grain = 2 * pigment[..., 0] - 1
                self.assertLess(abs(grain.mean()), .002)
                self.assertGreater(grain.std(), .01)
                np.testing.assert_allclose(response[..., 2], .5 - .48*grain, atol=1e-6)
                for axis in (0, 1):
                    delta = abs(np.roll(grain, -1, axis)-grain)
                    self.assertLess(np.take(delta, -1, axis).mean(), 2*delta.mean())

    def test_coarse_response_follows_the_same_yarns(self):
        for name in ("CityPoiCloth", "PortFabric", "BarWornFabric", "BarPubCarpet"):
            full = 1024 if name.startswith("Bar") else 512
            colour = textile_wear.tone(name, full)
            size = 64 if full == 1024 else 256
            block = full // size
            expected = colour.reshape(size, block, size, block).mean(axis=(1, 3))
            np.testing.assert_allclose(textile_wear.tone(name, size), expected, atol=1e-6)

    def test_isolated_garments_keep_alpha_gutters_and_trim(self):
        canvas = PixelCanvas(128, 64)
        dye = (90, 82, 68, 127)
        canvas.rect(0, 0, 128, 64, dye)
        canvas.rect(19, 9, 28, 22, (105, 92, 78, 255))
        before = np.frombuffer(canvas.pixels, np.uint8).reshape(64, 128, 4).copy()
        textile_wear.tile(canvas, 0, 0, 64, 64, pigment=dye, gutter=6)
        after = np.frombuffer(canvas.pixels, np.uint8).reshape(before.shape)
        changed = np.any(before != after, axis=2)
        allowed = np.zeros(changed.shape, bool)
        allowed[6:58, 6:58] = True
        allowed[9:22, 19:28] = False
        self.assertFalse(changed[~allowed].any())
        self.assertGreater(changed.sum(), 1000)
        np.testing.assert_array_equal(before[..., 3], after[..., 3])


class HardwareWearTests(unittest.TestCase):
    def test_finishes_preserve_means_and_wrap(self):
        self.assertEqual(18, len(hardware_wear.RECIPES))
        for name in hardware_wear.RECIPES:
            with self.subTest(name=name):
                data = hardware_wear.tone(name, 256)
                self.assertLess(abs(data.mean()), .003)
                self.assertGreater(data.std(), .01)
                for axis in (0, 1):
                    delta = abs(np.roll(data, -1, axis) - data)
                    self.assertLess(np.take(delta, -1, axis).mean(), 2 * delta.mean())

    def test_polishing_follows_each_surface(self):
        for name in ("CityBusMetal", "CanneryStainless", "CanneryWorkSteel", "PawnshopTray"):
            data = hardware_wear.tone(name, 512)
            along = 0 if name == "PawnshopTray" else 1
            self.assertLess(abs(np.diff(data, axis=along)).mean(),
                            .5 * abs(np.diff(data, axis=1-along)).mean())
        np.testing.assert_array_equal(hardware_wear.tone("BarCounterBrass", 512),
                                      hardware_wear.tone("BarAgedBrass", 512))
        np.testing.assert_array_equal(hardware_wear.tone("ChurchInteriorMetal", 512)[:, ::86], 0)

    def test_rubber_excludes_donor_studs(self):
        source = hardware_wear.read(hardware_wear.PACK, hardware_wear.DIGEST)["mm1131_rough"]
        flat = hardware_wear.flat_rubber(source.astype(np.float32))
        self.assertGreater(flat.std(), 1.)
        for row in range(10):
            y = int((row + .5) * 76.8)
            for col in range(10):
                x = int((col + .5*(1-row%2)) * 76.8)
                self.assertEqual(flat[y, x], 0)


class InteriorWearTests(unittest.TestCase):
    def test_interiors_are_periodic_and_keep_their_palette(self):
        self.assertEqual(20, len(interior_wear.RECIPES))
        for name in interior_wear.RECIPES:
            with self.subTest(name=name):
                field = interior_wear.tone(name, 256)
                self.assertLess(abs(field.mean()), .012)
                self.assertGreater(field.std(), .003)
                np.testing.assert_array_equal(field, interior_wear.tone(name, 256))
                if name in ("SupermarketFloorRolls", "PawnshopFloor", "BarBottleFinishes"):
                    continue  # fitted charts
                for axis in (0, 1):
                    delta = abs(field - np.roll(field, -1, axis))
                    self.assertLess(np.take(delta, -1, axis).mean(), 2 * delta.mean())

    def test_scratches_stop_at_grout_and_customer_edge(self):
        tile = interior_wear.tone("SupermarketLinoleum", 512)
        np.testing.assert_array_equal(tile[::128], 0)
        np.testing.assert_array_equal(tile[:, ::128], 0)
        counter = interior_wear.tone("SupermarketCounter", 512)
        self.assertGreater(counter[40:130].std(), 20 * counter[-100:].std())

    def test_bottle_glass_labels_and_uv_guards_are_untouched(self):
        y, x = np.indices((192, 320))
        u, v = (x % 64) / 63, (y % 64) / 63
        marks = interior_wear.cap_marks(x // 64, y // 64, u, v)
        protected = (y // 64 != 1) | (u <= .035) | (u >= .965) | (v <= .035) | (v >= .965)
        np.testing.assert_array_equal(marks[protected], 0)
        for cap in np.hsplit(marks[64:128], 5):
            self.assertGreater(cap.std(), .005)


class TerrainWearTests(unittest.TestCase):
    def test_outdoor_pigment_and_relief_keep_coverage(self):
        # Four junctions and their atlas are baked by Unity from the two
        # road materials. There must be no extra pass over a composed sheet.
        self.assertEqual(len(terrain_wear.RECIPES), 47)
        self.assertTrue(mineral_wear.has_layer("VillageAsphalt"))
        self.assertFalse(mineral_wear.has_layer("VillageJunctionAtlas"))
        for name in terrain_wear.RECIPES:
            with self.subTest(name=name):
                rgba = np.full((128, 128, 4), .5, np.float32)
                rgba[..., 3] = np.linspace(0, 1, 128)
                original = rgba.copy()
                ground = mineral_wear.apply(name, rgba.copy(), "ground")
                model = mineral_wear.apply(name, rgba.copy(), "response")
                mineral_wear.apply(name, rgba, "albedo")
                self.assertGreater(rgba[..., 0].std(), .001)
                np.testing.assert_array_equal(rgba[..., 3], original[..., 3])
                np.testing.assert_array_equal(ground[..., 3], original[..., 3])
                np.testing.assert_allclose(ground[..., 0], 1.5 - 2 * model[..., 2], atol=1e-6)
                np.testing.assert_allclose(ground[..., 1] - .5, (rgba[..., 0] - .5) * 5/3, atol=1e-6)

    def test_non_square_charts_and_join_edges(self):
        chart = terrain_wear.tone("LaundryFloor", (96, 128), (8.6, 6.6))
        self.assertEqual(chart.shape, (96, 128))
        for axis in (0, 1):
            delta = abs(np.roll(chart, -1, axis) - chart)
            self.assertLess(np.take(delta, -1, axis).mean(), 2 * delta.mean())
        # The eastern join wraps along the road, never across the two soils.
        response = np.full((128, 128, 4), .5, np.float32)
        mineral_wear.apply("CityEastGroundTransition", response, "response")
        np.testing.assert_array_equal(response[[0, -1], :, 1], .5)
        self.assertGreater(response[:, 0, 0].std(), 0)


class MineralWearTests(unittest.TestCase):
    def test_connected_graphs_have_matching_model_and_ground_relief(self):
        self.assertEqual(35, len(mineral_wear.RECIPES))
        for name in mineral_wear.RECIPES:
            with self.subTest(name=name):
                pigment = np.full((128, 128, 3), .5, np.float32)
                model = np.full((128, 128, 4), .5, np.float32)
                ground = model.copy()
                mineral_wear.apply(name, pigment, "albedo")
                mineral_wear.apply(name, model, "response")
                mineral_wear.apply(name, ground, "ground")
                self.assertGreater(pigment.std(), .001)
                self.assertLess(abs(pigment.mean() - .5), .02)
                np.testing.assert_allclose(model[..., 3], 1 - ground[..., 2], atol=1e-6)
                np.testing.assert_allclose(ground[..., 0], 1.5 - 2 * model[..., 2], atol=1e-6)
                np.testing.assert_array_equal(ground[..., 3], .5)
                height = (ground[..., 1] - .5) * .0015
                for axis in (0, 1):
                    delta = np.roll(height, -1, axis) - np.roll(height, 1, axis)
                    expected = .5 + delta * len(height) / (4 * 2.4)
                    np.testing.assert_allclose(model[..., 1-axis], expected, atol=1e-6)

    def test_facade_normals_never_bridge_atlas_guards(self):
        for name, layout, nx, ny in (
            ("SupermarketWallAtlas", "quadrant_atlas", 2, 2),
            ("BuildingOldTownFacadePrimary", "building_side_atlas", 4, 1),
        ):
            row = dict(layout=layout, meters_per_tile=2.4, reference_dimensions_m=[15., 11., 8.])
            values = np.full((512, 512, 4), .5, np.float32)
            mineral_wear.apply(name, values, "response", row=row)
            for axis, count in ((0, ny), (1, nx)):
                slopes = np.moveaxis(values[..., 1-axis], axis, 0)
                np.testing.assert_array_equal(slopes[::512//count], .5)
                np.testing.assert_array_equal(slopes[512//count-1::512//count], .5)
                self.assertGreater(slopes.std(), 0)


class MaterialWearTests(unittest.TestCase):
    def test_repeating_layers_wrap_on_both_axes_and_retain_detail(self):
        u = np.arange(-16, 16) / 32.
        for name in wear.STRENGTH:
            with self.subTest(sheet=name):
                data = wear.field(name)
                self.assertTrue(np.isfinite(data).all())
                self.assertTrue((np.ptp(data, axis=(0, 1)) > 0).all())
                np.testing.assert_allclose(data[..., :2].mean(axis=(0, 1)), 0, atol=1e-5)
                np.testing.assert_allclose(wear.sample(name, u, -u),
                                           wear.sample(name, u + 1, -u - 1), atol=1e-6)

    def test_ground_and_model_encode_the_same_wear_with_opposite_gloss_conventions(self):
        for name in ("RoadTimber", "PortConcrete", "CityParkPaintedMetal"):
            model = np.full((64, 64, 4), .5, np.float32)
            ground = model.copy()
            wear.apply(name, model, "response", pitch=2.)
            wear.apply(name, ground, "ground", pitch=2.)
            _, depth, rough, _, _ = wear.sheet(name, 64)
            np.testing.assert_allclose(ground[..., 0], .5 - 2 * rough)
            np.testing.assert_allclose(ground[..., 1], .5 + depth / .0015)
            np.testing.assert_allclose(model[..., 2], .5 + rough)
            np.testing.assert_allclose(model[..., 3], 1 - ground[..., 2], atol=1e-7)
            np.testing.assert_array_equal(ground[..., 3], .5)
            dy, dx = np.gradient(depth, 2. / 64)
            for channel, derivative in enumerate((dx, dy)):
                np.testing.assert_allclose(model[1:-1, 1:-1, channel],
                                           .5 + .5 * derivative[1:-1, 1:-1])

    def test_facade_slopes_do_not_cross_chart_boundaries(self):
        row = dict(layout="building_side_atlas", meters_per_tile=1.,
                   reference_dimensions_m=(12., 8., 9.))
        values = np.full((256, 256, 4), .5, np.float32)
        wear.apply("BuildingResidentialFacadePrimary", values, "response", row=row)
        np.testing.assert_array_equal(values[:, ::64, 0], .5)
        np.testing.assert_array_equal(values[:, 63::64, 0], .5)
        self.assertGreater(np.ptp(values[..., 0]), 0)

    def test_finish_islands_preserve_neighbours_and_physical_channels(self):
        for owner, (columns, rows, active) in atlas.GRIDS.items():
            with self.subTest(owner=owner):
                size = 256 if owner == "crate" else 64
                sample = np.full((rows*size, columns*size, 4), 128, np.uint8)
                atlas.grid(owner, sample, "physical")
                np.testing.assert_array_equal(sample[..., [0, 1, 3]], 128)
                cells = sample[..., 2].reshape(rows, size, columns, size)
                changed = np.any(cells != 128, axis=(1, 3)).ravel()
                self.assertEqual(set(np.flatnonzero(changed)), set(active))
                if owner == "crate":
                    np.testing.assert_array_equal(sample[192:], 128)

    def test_cafe_graphics_and_empty_margins_remain_protected(self):
        n = 512
        panel = np.full((n, n, 4), 128, np.uint8)
        atlas.cafe("CafeMetalDetail", panel)
        np.testing.assert_array_equal(panel[6:122, 6:122], 128)
        np.testing.assert_array_equal(panel[..., 3], 128)
        for label in ("Glass", "Menu", "Poster", "Sign", "Label"):
            self.assertIsNone(local_wear.chart("Enamel", label, .5, .5, 1., 1., 1.))

    def test_repeated_material_roughness_preserves_slope_and_cavity(self):
        for name in local_wear.RECIPES:
            with self.subTest(name=name):
                data = np.full((128, 128, 4), .5, np.float32)
                local_wear.sheet(name, data, "response")
                np.testing.assert_array_equal(data[..., [0, 1, 3]], .5)
                self.assertGreater(np.ptp(data[..., 2]), .001)

    def test_bathroom_cracks_stop_at_grout(self):
        axis = np.arange(512) / 64.
        cracks, _, _ = graphs.tile(*np.meshgrid(axis, axis), threshold=.68)
        self.assertGreater(cracks.max(), 0)
        np.testing.assert_array_equal(cracks[::64, :], 0)
        np.testing.assert_array_equal(cracks[:, ::64], 0)


if __name__ == "__main__":
    unittest.main()
