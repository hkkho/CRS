"""Regression tests for the isolated 32-point IAEA69 grid."""
from itertools import product
import json
import unittest

from grid import BASE, DATA, FIELDS, IAEA_HASH, PERTURBATIONS, BRANCHES, check_state, reconstruct, validate_holdout
from lookup import lookup


class GridTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.data = json.loads((DATA / 'iaea-study.json').read_bytes())
        cls.branches = cls.data['branches']

    def test_reference_and_shared_inventory(self):
        benchmark = json.loads((DATA / 'independent-lattice.json').read_bytes())
        self.assertEqual(self.data['energyBoundsEv'], [1e7, 0.625, 1e-5])
        self.assertEqual(self.data['iaea69Sha256'], IAEA_HASH)
        self.assertEqual(self.data['adaptedLibrySha256'], benchmark['adaptedLibrySha256'])
        self.assertEqual(self.data['reference'], BASE)
        self.assertEqual(self.data['columns'], FIELDS)
        reference = self.branches['reference']['rows']
        self.assertEqual(reference, benchmark['branches']['reference']['rows'])
        self.assertEqual(len(reference), 32)
        for case in (1, *PERTURBATIONS):
            name, changes = BRANCHES[case - 1]
            branch = self.branches[name]
            self.assertEqual(branch['changes'], changes)
            self.assertEqual(len(branch['rows']), len(reference))
            for row, base in zip(branch['rows'], reference):
                self.assertEqual(row[0], base[0])
                self.assertEqual(row[15:], base[15:])
                kinf, k = reconstruct(row)
                self.assertAlmostEqual(kinf, row[1], delta=1e-5)
                self.assertAlmostEqual(k, 1, delta=1e-5)

    def test_complete_grid_and_interpolation(self):
        coordinates = set(product([303.15, 960.15, 2073.15], [758.016, 1082.88, 1191.168]))
        self.assertEqual(len(self.branches), 9)
        for branch in self.branches.values():
            point = BASE | branch['changes']
            coordinates.remove((point['fuelK'], point['moderatorKgM3']))
            sample = branch['rows'][21]
            self.assertEqual(list(lookup(self.data, sample[0], **branch['changes']).values()), sample)
        self.assertFalse(coordinates)
        for temp, density in product([800, 1120.3], [1078.76, 1087]):
            result = lookup(self.data, 7204, fuelK=temp, moderatorKgM3=density)
            self.assertTrue(all(result[field] > 0 for field in FIELDS[3:13]))

    def test_reject_incorrect_transport_coordinates(self):
        log = ('>|PARAMETERS USED SUITE |\n>| 98.6938 99.966 |\n'
               '>| 0.8064 1.08288 |\n>| 562.15 346.15 960.15 |')
        check_state(log, {})
        with self.assertRaises(ValueError):
            check_state(log, {'fuelK': 303.15})

    def test_holdout_is_independent_of_grid(self):
        sample = json.loads((DATA / 'iaea-holdout.json').read_bytes())
        self.assertEqual(sample['iaea69Sha256'], self.data['iaea69Sha256'])
        self.assertEqual(sample['energyBoundsEv'], self.data['energyBoundsEv'])
        self.assertIsNone(self.data['holdout'])
        held = sample['holdout']
        self.assertEqual(held['changes'], {'fuelK': 1100, 'moderatorKgM3': 1060})
        self.assertNotIn(held['changes'], [b['changes'] for b in self.branches.values()])
        self.assertEqual(len(held['rows']), 32)
        for row, base in zip(held['rows'], self.branches['reference']['rows']):
            self.assertEqual(row[0], base[0])
            self.assertEqual(row[15:], base[15:])
        stats = validate_holdout(self.data, held)
        self.assertEqual(sample['errors'], stats)
        self.assertGreater(stats['maxAbsolute']['kInfinity'], 0)
