"""Run with python -m unittest discover -s tools/BundleLibrary."""
import json
import math
from pathlib import Path
import unittest

from kinf import average, crossing, reconstruct
from lookup import errors, lookup


class BundleLibraryTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        path = Path(__file__).resolve().parents[2] / 'data' / 'comparisons' / 'bundle37.json'
        cls.data = json.loads(path.read_bytes())
        cls.reference = cls.data['branches']['reference']['rows']

    def test_integral_uses_interval_width_and_partial_last_interval(self):
        rows = [(0, 1.2), (1, 1.1), (4, 0.8)]
        self.assertAlmostEqual(1.1, average(rows, 2))
        self.assertAlmostEqual(2, crossing(rows, 1.1, 1, 4))
        for end in (0, 5):
            with self.assertRaises(ValueError):
                average(rows, end)
        with self.assertRaises(ValueError):
            crossing(rows, 1.3, 1, 4)

    def test_export_reproduces_dragon_critical_spectrum(self):
        for name, branch in self.data['branches'].items():
            for row in branch['rows']:
                with self.subTest(branch=name, burnup=row[0]):
                    kinf, k = reconstruct(row)
                    self.assertAlmostEqual(row[1], kinf, delta=1e-5)
                    self.assertAlmostEqual(1, k, delta=1e-5)

    def test_burnup_poison_audit_keeps_capture_and_removal_diagnostics_distinct(self):
        path = Path(__file__).resolve().parents[2] / 'data/comparisons/bundle37-poison-audit.json'
        audit = json.loads(path.read_bytes())
        self.assertEqual(audit['e6mlibSha256'], self.data['e6mlibSha256'])
        rows = audit['rows']
        self.assertEqual(len(rows), 32)
        self.assertIsNone(rows[0]['removalDifferenceM2'])
        early, reference, late = rows[1], rows[21], rows[26]
        self.assertAlmostEqual(reference['b1ThermalToFast'], 1.90995, places=5)
        self.assertGreater(reference['zeroBucklingThermalToFast'], reference['b1ThermalToFast'])
        self.assertGreater(early['xeCaptureM2'][1], late['xeCaptureM2'][1])
        self.assertGreater(late['xeCaptureM2'][1], late['removalDifferenceM2'][1])
        self.assertGreater(late['xenonDirectYield'], early['xenonDirectYield'])
        self.assertGreater(late['heatingMeVPerFission'], early['heatingMeVPerFission'])

    def test_coolant_audit_retains_joint_response_and_independent_reference(self):
        path = Path(__file__).resolve().parents[2] / 'data/comparisons/bundle37-coolant-audit.json'
        audit = json.loads(path.read_bytes())
        self.assertEqual(audit['e6mlibSha256'], self.data['e6mlibSha256'])
        self.assertEqual(len(audit['branches']), 7)
        rows = audit['diagnostics']
        self.assertEqual(len(rows), 32)
        self.assertAlmostEqual(rows[25]['outletMinusInletMk'], 2.7567213, places=6)
        self.assertLess(rows[0]['fuelAtNominalCoolantMk'], 0)
        self.assertGreater(rows[25]['fuelAtNominalCoolantMk'], 0)
        self.assertGreater(rows[25]['jointMinusAdditiveMk'], 0)
        self.assertLess(max(abs(row['nominalCoolantInterpolationErrorMk']) for row in rows), 0.01)

    def test_refined_cycle_grid_and_integral(self):
        from export import BRANCHES, CYCLE_GRID
        path = Path(__file__).resolve().parents[2] / 'data/comparisons/depletion-study.json'
        study = json.loads(path.read_bytes())
        self.assertEqual({BRANCHES[i - 1][0] for i in CYCLE_GRID}, set(study['branches']))
        self.assertEqual(self.data['reference'], study['reference'])
        self.assertEqual(self.data['e6mlibSha256'], study['e6mlibSha256'])
        rows = study['branches']['reference']['rows']
        self.assertEqual(32, len(rows))
        self.assertAlmostEqual(1.052259, average(rows, 2064000 / (19.1 * 15)), delta=1e-6)
        for branch in study['branches'].values():
            if 'powerMWPerT' not in branch['changes']:
                self.assertEqual([r[0] for r in rows], [r[0] for r in branch['rows']])
            for row in branch['rows']:
                kinf, k = reconstruct(row)
                self.assertAlmostEqual(row[1], kinf, delta=1e-5)
                self.assertAlmostEqual(1, k, delta=1e-5)

    def test_reference_and_coverage(self):
        self.assertEqual(29, len(self.data['branches']))
        self.assertEqual(14, len(self.reference))
        self.assertEqual([1e7, 0.625, 0.0002], self.data['energyBoundsEv'])
        self.assertAlmostEqual(1.120110, self.reference[0][1], delta=1e-5)
        self.assertAlmostEqual(30000, self.reference[-1][0], delta=0.2)
        # The estimated depletion ages depend slightly on the history.
        for branch in self.data['branches'].values():
            rows = branch['rows']
            self.assertEqual(len(self.reference), len(rows))
            self.assertTrue(all(a[0] < b[0] for a, b in zip(rows, rows[1:])))
            for row in rows:
                self.assertEqual(len(self.data['columns']), len(row))
                self.assertTrue(all(map(math.isfinite, row)))
                self.assertGreater(min(row[3:13]), 0)
                self.assertAlmostEqual(1, sum(row[13:15]), places=6)
                self.assertGreater(row[5], row[7])
                self.assertGreater(row[6], row[8])

    def test_all_tabulated_states_round_trip(self):
        for name, branch in self.data['branches'].items():
            for row in branch['rows']:
                actual = lookup(self.data, row[0], **branch['changes'])
                self.assertEqual(row, list(actual.values()), name)

    def test_fresh_macrolib_units_and_transfer_orientation(self):
        # Independently transcribed from the reference EDI records in cm.
        fresh = lookup(self.data, 0)
        self.assertAlmostEqual(1.35418427 / 100, fresh['diffusionFastM'], places=10)
        self.assertAlmostEqual(0.00382900541 * 100, fresh['absorptionThermalPerM'])
        self.assertAlmostEqual(0.00869813096 * 100, fresh['downscatterPerM'])
        self.assertAlmostEqual(0.0000723920602 * 100, fresh['upscatterPerM'])

    def test_multilinear_midpoint(self):
        names = ('reference', 'hotFuel', 'denseModerator', 'hotFuelDenseModerator')
        rows = [self.data['branches'][n]['rows'][i] for n in names for i in (5, 6)]
        result = lookup(self.data, (rows[0][0]+rows[1][0])/2,
                        fuelK=(960.15+2073.15)/2, moderatorKgM3=(1082.88+1191.168)/2)
        for column, value in enumerate(result.values()):
            self.assertTrue(math.isclose(value, sum(row[column] for row in rows)/8, rel_tol=1e-12))

    def test_rejects_extrapolation_and_missing_interactions(self):
        for state in (dict(fuelK=3000), dict(pressure=0), dict(removed='unknown'),
                      dict(fuelK=1000, boronPpm=1), dict(coolantK=math.nan)):
            with self.assertRaises(ValueError):
                lookup(self.data, 1000, **state)
        with self.assertRaises(ValueError):
            lookup(self.data, -1)

    def test_removal_branches(self):
        for poison in ('Xe135', 'Sm149', 'Np239'):
            column = poison.lower() + 'PerM3'
            self.assertGreater(lookup(self.data, 5000)[column], 1e18)
            self.assertLess(lookup(self.data, 5000, removed=poison)[column], 1e12)

    def test_holdout_is_independent(self):
        self.assertNotIn('holdout', self.data['branches'])
        residual = errors(self.data)
        self.assertGreater(residual['kInfinity'], 0)
        self.assertLess(residual['kInfinity'], 0.002)
