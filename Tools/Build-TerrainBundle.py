"""Build a local-only terrain correction bundle from this game's installed RoadClip asset."""

import argparse
from hashlib import sha256
from copy import copy, deepcopy
from pathlib import Path

import UnityPy
from UnityPy.enums import ClassIDType
from UnityPy.files import BundleFile, ObjectReader
from UnityPy.files.BundleFile import ArchiveFlags
from UnityPy.files.SerializedFile import SerializedType
from UnityPy.helpers import Tpk, TypeTreeHelper
from UnityPy.streams import EndianBinaryWriter


SHADER_NAME = "Hidden/TerrainCascade/RoadClip"
# Original serialized RoadClip object (including all GPU programs), 1.6.3f1 / 1.6.4f1.
SOURCE_SHA256 = "df83e7cec99b4f9f936aa854e526b222c9ef719d4b8a6352306c9ec1b2dd9648"
BUNDLE_NAME = "fpc-terrain-road-clip"
SHADERS = {"road-clip": (0,)}


def encode(value, node, assets):
    writer = EndianBinaryWriter(endian=assets.header.endian)
    TypeTreeHelper.write_typetree(value, node, writer, assets)
    return writer.bytes


def build(resources, output):
    env = UnityPy.load(str(resources))
    source = next(o for o in env.objects if o.type == ClassIDType.Shader
                  and o.path_id == 636)
    raw = source.get_raw_data()
    digest = sha256(raw).hexdigest()
    if digest != SOURCE_SHA256:
        raise ValueError(f"Unvalidated RoadClip source SHA-256: {digest}")
    tree = source.read_typetree()
    original = source.assets_file
    parsed = tree["m_ParsedForm"]
    if (original.unity_version != "2022.3.71f1" or
            original.header.version != 22 or original._m_target_platform != 19 or
            parsed["m_Name"] != SHADER_NAME or tree["platforms"] != [4] or
            tree["m_Dependencies"] or len(parsed["m_SubShaders"]) != 1):
        raise ValueError("RoadClip asset does not match the investigated Windows build")
    passes = parsed["m_SubShaders"][0]["m_Passes"]
    if len(passes) != 5:
        raise ValueError("Unexpected RoadClip pass count")
    for i in (0, 2):
        state = passes[i]["m_State"]
        if (state["stencilOp"]["pass"]["val"], state["stencilOp"]["zFail"]["val"],
                state["zTest"]["val"], state["stencilWriteMask"]["val"]) != (5, 0, 4, 192):
            raise ValueError(f"RoadClip pass {i} does not use the expected depth-pass parity")
    resolve = passes[3]["m_State"]
    if (resolve["stencilOp"]["comp"]["val"], resolve["stencilRef"]["val"],
            resolve["stencilReadMask"]["val"]) != (3, 192, 192):
        raise ValueError("RoadClip resolve pass differs from the investigated build")

    assets = copy(original)
    assets._enable_type_tree = True
    assets.flags = 4  # Serialized-file entry in the UnityFS directory.
    assets.objects = {}
    assets.script_types = []
    assets.externals = []
    assets.ref_types = []
    shader_type = copy(source.serialized_type)
    shader_type.node = Tpk.get_typetree_node(ClassIDType.Shader, original.version)
    shader_type.type_dependencies = ()
    manifest_type = SerializedType.__new__(SerializedType)
    manifest_type.__attrs_init__(ClassIDType.AssetBundle, is_stripped_type=False,
                                old_type_hash=bytes(16),
                                node=Tpk.get_typetree_node(ClassIDType.AssetBundle, original.version),
                                type_dependencies=())
    assets.types = [manifest_type, shader_type]
    for kind in assets.types:
        for index, node in enumerate(kind.node.traverse()):
            if node.m_Index is None:
                node.m_Index = index
            for field in ("m_TypeFlags", "m_MetaFlag", "m_RefTypeHash"):
                if getattr(node, field) is None:
                    setattr(node, field, 0)
    if encode(tree, shader_type.node, assets) != raw:
        raise ValueError("Shader serializer did not reproduce the original bytes")

    def add(path_id, type_id, value):
        kind = assets.types[type_id]
        data = encode(value, kind.node, assets)
        assets.objects[path_id] = ObjectReader(
            assets, source.reader, path_id, type_id, kind, kind.class_id,
            ClassIDType(kind.class_id), 0, len(data), None, None, data=data)

    preload = []
    container = []
    expected = {}
    variants = SHADERS
    for index, (name, indices) in enumerate(variants.items()):
        variant = deepcopy(tree)
        variant["m_ParsedForm"]["m_Name"] = "Hidden/FirstPersonCameraContinued/RoadClip"
        for i in indices:
            stencil = variant["m_ParsedForm"]["m_SubShaders"][0]["m_Passes"][i]["m_State"]["stencilOp"]
            stencil["pass"]["val"] = 0  # Keep
            stencil["zFail"]["val"] = 5  # Invert
        path_id = index + 2
        asset_name = f"assets/fpc-terrain/{name}.shader"
        ptr = {"m_FileID": 0, "m_PathID": path_id}
        preload.append(ptr)
        container.append((asset_name, {"preloadIndex": index, "preloadSize": 1, "asset": ptr}))
        expected[path_id] = variant
        add(path_id, 1, variant)

    manifest = {
        "m_Name": BUNDLE_NAME, "m_PreloadTable": preload, "m_Container": container,
        "m_MainAsset": {"preloadIndex": 0, "preloadSize": 0,
                        "asset": {"m_FileID": 0, "m_PathID": 0}},
        "m_RuntimeCompatibility": 1, "m_AssetBundleName": BUNDLE_NAME,
        "m_Dependencies": [], "m_IsStreamedSceneAssetBundle": False,
        "m_ExplicitDataLayout": 0, "m_PathFlags": 0, "m_SceneHashes": [],
    }
    add(1, 0, manifest)
    bundle = BundleFile.__new__(BundleFile)
    bundle.signature, bundle.version = "UnityFS", 7
    bundle.version_player, bundle.version_engine = "5.x.x", original.unity_version
    bundle.dataflags = ArchiveFlags(64)
    bundle._uses_block_alignment = True
    bundle.files = {"CAB-fpc-terrain-road-clip": assets}
    data = bundle.save()
    reloaded = UnityPy.load(data)
    shaders = {o.path_id: o.read_typetree() for o in reloaded.objects
               if o.type == ClassIDType.Shader}
    if shaders != expected:
        raise ValueError("Shader serialization round trip changed data")
    manifest_read = next(o.read_typetree() for o in reloaded.objects
                         if o.type == ClassIDType.AssetBundle)
    if manifest_read["m_Container"] != container:
        raise ValueError("AssetBundle manifest did not round trip")
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_bytes(data)
    print(f"Verified {len(shaders)} shader assets and manifest in {output} ({len(data)} bytes)")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("resources", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    build(args.resources, args.output)
