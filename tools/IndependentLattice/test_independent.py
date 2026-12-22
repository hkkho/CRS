"""Run with python -m unittest discover -s tools/IndependentLattice."""
import json
import unittest

from compare import DATA, END, FIELDS, GRIDS, audit
from generate_iaea import IAEA_HASH, ELEMENT_SUMS, collapse_alloys


class IndependentTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.data = json.loads((DATA / 'independent-lattice.json').read_bytes())

    def test_paired_histories(self):
        self.assertEqual(self.data['columns'], FIELDS)
        self.assertEqual(self.data['iaea69Sha256'], IAEA_HASH)
        self.assertEqual(self.data['meanToMWdPerT'], END)
        cases = self.data['branches']
        for count, suffix in [(14, '14'), (32, '')]:
            expected = json.loads((DATA / GRIDS[count]).read_bytes())['branches']['reference']['rows']
            self.assertEqual(cases['control' + suffix]['rows'], expected)
            reference = cases['reference' + suffix]
            self.assertEqual(reference['energyBoundsEv'], [1e7, 0.625, 1e-5])
            self.assertEqual(len(reference['rows']), count)
            for row, control in zip(reference['rows'], expected):
                self.assertAlmostEqual(row[0], control[0], delta=0.25)
                self.assertEqual(len(row), len(FIELDS))
                self.assertNotEqual(row[1], control[1])
                if row[0] > 0:
                    self.assertTrue(min(row[15:18]) > 1e12)

    def test_balance_and_integrals(self):
        for branch in self.data['branches'].values():
            for field, result in audit(branch['rows']).items():
                self.assertAlmostEqual(branch[field], result, places=9)

    def test_alloy_numeric_formats_and_missing_isotopes(self):
        # Synthetic single-entry elemental groups with a split zirconium sum.
        source = ''.join(f'  {element}90 {weight}\n' for element, weight in ELEMENT_SUMS)
        expected = collapse_alloys(source)
        self.assertIn("ZR = '91' 97.31328100", expected)
        self.assertIn("NB = '93' 2.58000000", expected)
        self.assertIn("FE = '2056' 0.04678020", expected)
        self.assertIn("CR = '52' 0.00808790", expected)
        self.assertIn("NI = '58' 0.00349990", expected)
        changed = source.replace('ZR90 97.313281', 'ZR90PT 97\n  ZR91PT 3.13281D-1')
        self.assertEqual(expected, collapse_alloys(changed.replace('NB90 2.58', 'NB93 258e-2')))
        with self.assertRaises(ValueError):
            collapse_alloys(changed.replace('ZR91PT', 'unexpected'))
        with self.assertRaises(ValueError):
            collapse_alloys(changed.replace('97\n', '96\n'))
