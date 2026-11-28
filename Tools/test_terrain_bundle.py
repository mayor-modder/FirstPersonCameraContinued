"""Validate the generated local bundle against the installed source shader."""
import sys
import unittest
import runpy
from copy import copy, deepcopy
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
from unittest.mock import patch
import UnityPy
from UnityPy.enums import ClassIDType
from UnityPy.streams import EndianBinaryReader


class TerrainBundleTests(unittest.TestCase):
    def test_changed_gpu_program_is_rejected_before_writing(self):
        env = UnityPy.load(sys.argv[1])
        shader = next(o for o in env.objects if o.type == ClassIDType.Shader and o.path_id == 636)
        tree = shader.read_typetree()
        blob = bytearray(tree['compressedBlob'])
        blob[-1] ^= 1
        tree['compressedBlob'] = bytes(blob)
        # Use a fresh input reader: UnityPy keeps pending edits separately from source bytes.
        changed = copy(shader)
        data = changed.save_typetree(tree)
        changed.reader = EndianBinaryReader(data, endian=shader.reader.endian)
        changed.byte_start, changed.byte_size = 0, len(data)
        build = runpy.run_path(str(Path(__file__).with_name('Build-TerrainBundle.py')))['build']
        with TemporaryDirectory() as folder, patch.object(UnityPy, 'load', return_value=SimpleNamespace(objects=[changed])):
            output = Path(folder) / 'trial.bundle'
            with self.assertRaisesRegex(ValueError, 'Unvalidated RoadClip source SHA-256'):
                build(Path(sys.argv[1]), output)
            self.assertFalse(output.exists())

    def test_only_road_depth_parity_changes(self):
        self.assertTrue(Path(sys.argv[1]).is_file(), 'Missing installed source assets')
        self.assertTrue(Path(sys.argv[2]).is_file(), 'Missing generated shader bundle')
        source = UnityPy.load(str(Path(sys.argv[1])))
        original = next(o.read_typetree() for o in source.objects
                        if o.type == ClassIDType.Shader and o.path_id == 636)
        bundle = UnityPy.load(str(Path(sys.argv[2])))
        shaders = [o.read_typetree() for o in bundle.objects if o.type == ClassIDType.Shader]
        self.assertEqual(len(shaders), 1)
        expected = deepcopy(original)
        expected['m_ParsedForm']['m_Name'] = 'Hidden/FirstPersonCameraContinued/RoadClip'
        stencil = expected['m_ParsedForm']['m_SubShaders'][0]['m_Passes'][0]['m_State']['stencilOp']
        self.assertEqual((stencil['pass']['val'], stencil['zFail']['val']), (5, 0))
        stencil['pass']['val'], stencil['zFail']['val'] = 0, 5
        # Whole-tree equality also covers GPU bytecode, other passes, masks and depth state.
        self.assertTrue(shaders[0] == expected, 'Shader differs beyond the allowed name and pass 0 stencil change')
        manifest = next(o.read_typetree() for o in bundle.objects if o.type == ClassIDType.AssetBundle)
        self.assertEqual(manifest['m_Dependencies'], [])
        self.assertEqual([name for name, _ in manifest['m_Container']],
                         ['assets/fpc-terrain/road-clip.shader'])


if __name__ == '__main__':
    unittest.main(argv=[sys.argv[0]])
