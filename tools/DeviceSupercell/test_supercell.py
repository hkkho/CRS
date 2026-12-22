"""Run python -m unittest discover -s tools/DeviceSupercell."""
import io
import json
from increments import ROOT, write_increments
import math
from pathlib import Path
import unittest

from generate import STATES, SUPPORT, SOURCE_HASH, LIB_HASH


class DeviceTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.data = json.loads((Path(__file__).resolve().parents[2] /
                               'data/comparisons/device-supercell.json').read_bytes())

    def test_exported_balance(self):
        self.assertEqual(SUPPORT, self.data['supportM'])
        self.assertEqual([1e7, 0.625, 1e-5], self.data['energyBoundsEv'])
        self.assertEqual(SOURCE_HASH, self.data['proceduresSha256'])
        self.assertEqual(LIB_HASH, self.data['iaea69Sha256'])
        self.assertEqual(set(STATES), set(self.data['states']))
        for state, cell in self.data['states'].items():
            with self.subTest(state=state):
                self.assertTrue(all(math.isfinite(x) and x > 0 for x in cell.values()))
                a, b, u, v, f, g = [cell[name + 'PerM'] for name in
                                    ('absorptionFast', 'absorptionThermal', 'downscatter', 'upscatter',
                                     'nuFissionFast', 'nuFissionThermal')]
                ratio = u / (b + v)
                self.assertAlmostEqual((f + ratio * g) / (a + ratio * b),
                                       self.data['kEffective'][state], delta=3e-6)

    def test_published_increment_table_matches_states(self):
        buffer = io.StringIO()
        write_increments(self.data['states'], buffer)
        self.assertEqual((ROOT / 'device-increments.csv').read_text(), buffer.getvalue())

    def test_paired_states(self):
        k = self.data['kEffective']
        self.assertAlmostEqual(k['bare'], 1.114261, delta=1e-5)
        self.assertTrue(k['bare'] > k['zoneEmpty'] > k['zoneFull'])
        self.assertTrue(k['adjusterBare'] > k['adjusterEmpty'] > k['adjusterOuter'] > k['adjusterInner'])
        states = self.data['states']
        for name in ('absorptionThermalPerM', 'downscatterPerM'):
            self.assertGreater(states['zoneFull'][name], states['zoneEmpty'][name])
        self.assertLess(states['zoneFull']['nuFissionThermalPerM'], states['zoneEmpty']['nuFissionThermalPerM'])

    def test_e6mlib_depletion_pair(self):
        self.assert_pair('device-e6-fresh.json', 'device-depleted.json', 'e6mlibSha256', 0.0002)

    def test_endpoint_inventory_requires_unique_original_checkpoint(self):
        from history import checkpoint_driver
        original = 'BFILE := BURNUP ;'
        self.assertEqual(checkpoint_driver(original), 'BFILE := LIBR ;')
        for bad in ('', original * 2, original + 'BFILE := LIBR ;'):
            with self.assertRaises(ValueError):
                checkpoint_driver(bad)

    def test_fresh_checkpoint_position_and_loop_guard(self):
        from history import checkpoint_flux
        source = """WHILE LEVEL Nburn 1 + < DO
  IF LEVEL 1 > THEN
    IF LEVEL 2 > THEN
      BURNUP LIBR  := EVO: BURNUP LIBR CFLUX TRKF ::
    ELSE
      BURNUP LIBR  := EVO: LIBR CFLUX TRKF ::
    ENDIF ;
    CFLUX := FLU: CFLUX SYST LIBR TRKF :: TYPE B B1 PNL ;
  ELSE
    LIBR := SHI: LIBR TRKS TLINES ;
    SYST := ASM: LIBR TRKF TLINEF ;
    CFLUX := FLU: SYST LIBR TRKF :: TYPE B B1 PNL ;
  ENDIF ;"""
        result = checkpoint_flux(source)
        self.assertEqual(result.count('FRESH := LIBR ;'), 1)
        self.assertIn('FRESH := LIBR ;', result.rsplit('  ELSE', 1)[1])
        self.assertLess(result.index('IF LEVEL 23 = THEN'), result.index(':= EVO:'))
        for bad in [source * 2, source.replace('LEVEL 1 >', 'LEVEL 2 >'),
                    source.replace('    CFLUX := FLU: SYST', '    CFLUX := FLU: OTHER'),
                    source.replace('WHILE LEVEL Nburn', 'WHILE LEVEL 42')]:
            with self.assertRaises(ValueError):
                checkpoint_flux(bad)

    def test_iaea69_depletion_pair(self):
        self.assert_pair('device-iaea-fresh.json', 'device-iaea-depleted.json', 'iaea69Sha256', 1e-5)

    def assert_pair(self, first, last, digest, cutoff):
        fresh, depleted = [json.loads((ROOT / name).read_bytes()) for name in (first, last)]
        reference = json.loads((ROOT / 'independent-lattice.json').read_bytes())
        self.assertEqual(fresh[digest], reference[digest])
        self.assertEqual(fresh['burnupMWdPerT'], 0)
        self.assertAlmostEqual(depleted['burnupMWdPerT'], 3600, delta=0.01)
        self.assertNotEqual(fresh['inventorySha256'], depleted['inventorySha256'])
        for name in ('tracking', digest, 'powerMWPerT'):
            self.assertEqual(fresh[name], depleted[name])
        for library in (fresh, depleted):
            self.assertEqual(library['energyBoundsEv'], [1e7, 0.625, cutoff])
            self.assertEqual(library['supportM'], SUPPORT)
            self.assertEqual(set(library['states']), set(STATES))
            k = library['kEffective']
            self.assertTrue(k['bare'] > k['zoneEmpty'] > k['zoneFull'])
            self.assertTrue(k['adjusterBare'] > k['adjusterEmpty'] > k['adjusterOuter'] > k['adjusterInner'])
            for state, cell in library['states'].items():
                self.assertGreater(fresh['kEffective'][state], depleted['kEffective'][state])
                a, b, u, v, f, g = [cell[name + 'PerM'] for name in
                                    ('absorptionFast', 'absorptionThermal', 'downscatter', 'upscatter',
                                     'nuFissionFast', 'nuFissionThermal')]
                ratio = u / (b + v)
                self.assertAlmostEqual((f + ratio * g) / (a + ratio * b), k[state], delta=1e-4)
