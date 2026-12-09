using System.Runtime.InteropServices;
namespace Mazesta.Diagnostics.Gpu.Render;

/// <summary>
/// Intel's Embree (the ray tracing kernels Corona, Cycles and other renderers use) through its C interface: the reference engine the CPU
/// render is measured against. Its two libraries (embree4.dll, tbb12.dll) are loaded from the program's Redist folder by their full path, so
/// a machine without them (or with a processor Embree cannot run on) simply has no Embree and <see cref="TryLoad"/> says why.
/// </summary>
internal static unsafe class Embree
{
    public const int GeometryTriangle = 0, GeometryInstance = 121, BufferIndex = 0, BufferVertex = 1, FormatUint3 = 0x5003, FormatFloat3 = 0x9003, FormatFloat3x4ColumnMajor = 0x9234, QualityHigh = 2;
    public const uint InvalidId = uint.MaxValue;

    /// <summary>RTCRayHit as Embree 4.5 builds it for Windows (instance arrays on): a ray of 48 bytes and a hit of 48, both 16-aligned.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 96)]
    public struct RayHit
    {
        [FieldOffset(0)] public float OrgX; [FieldOffset(4)] public float OrgY; [FieldOffset(8)] public float OrgZ; [FieldOffset(12)] public float TNear;
        [FieldOffset(16)] public float DirX; [FieldOffset(20)] public float DirY; [FieldOffset(24)] public float DirZ; [FieldOffset(28)] public float Time;
        [FieldOffset(32)] public float TFar; [FieldOffset(36)] public uint Mask; [FieldOffset(40)] public uint Id; [FieldOffset(44)] public uint Flags;
        [FieldOffset(48)] public float NgX; [FieldOffset(52)] public float NgY; [FieldOffset(56)] public float NgZ; [FieldOffset(60)] public float U;
        [FieldOffset(64)] public float V; [FieldOffset(68)] public uint PrimId; [FieldOffset(72)] public uint GeomId; [FieldOffset(76)] public uint InstId; [FieldOffset(80)] public uint InstPrimId;
    }

    private static delegate* unmanaged[Cdecl]<byte*, nint> _newDevice;
    private static delegate* unmanaged[Cdecl]<nint, void> _releaseDevice, _releaseScene, _releaseGeometry, _commitScene, _commitGeometry;
    private static delegate* unmanaged[Cdecl]<nint, nint> _newScene;
    private static delegate* unmanaged[Cdecl]<nint, int, void> _setSceneBuildQuality;
    private static delegate* unmanaged[Cdecl]<nint, nint, uint, void> _attachGeometryById;
    private static delegate* unmanaged[Cdecl]<nint, int, nint> _newGeometry;
    private static delegate* unmanaged[Cdecl]<nint, int, uint, int, void*, nuint, nuint, nuint, void> _setSharedBuffer;
    private static delegate* unmanaged[Cdecl]<nint, nint, void> _setInstancedScene;
    private static delegate* unmanaged[Cdecl]<nint, uint, int, void*, void> _setTransform;
    private static delegate* unmanaged[Cdecl]<nint, RayHit*, void*, void> _intersect1;
    private static delegate* unmanaged[Cdecl]<nint, int> _deviceError;
    private static delegate* unmanaged[Cdecl]<nint, int, nint> _deviceProperty;
    private static string? _error; private static bool _tried;
    private static readonly object Gate = new();

    /// <summary>Loads the libraries once; false (with <paramref name="error"/>) when they are not there or will not run here.</summary>
    public static bool TryLoad(out string error)
    {
        lock (Gate)
        {
            if (!_tried)
            {
                _tried = true;
                try { Load(); } catch (Exception e) { _error = e.Message; }
            }
            error = _error ?? ""; return _error is null;
        }
    }

    private static void Load()
    {
        string? folder = new[] { Environment.GetEnvironmentVariable("MAZESTA_EMBREE_DIR"), Path.Combine(AppContext.BaseDirectory, "Redist"), AppContext.BaseDirectory }
            .FirstOrDefault(d => !string.IsNullOrEmpty(d) && File.Exists(Path.Combine(d, "embree4.dll")));
        if (folder is null) throw new FileNotFoundException("embree4.dll is not in the Redist folder");
        string tbb = Path.Combine(folder, "tbb12.dll"); if (File.Exists(tbb)) NativeLibrary.Load(tbb);
        nint lib = NativeLibrary.Load(Path.Combine(folder, "embree4.dll"));
        nint F(string name) => NativeLibrary.GetExport(lib, name);
        _newDevice = (delegate* unmanaged[Cdecl]<byte*, nint>)F("rtcNewDevice"); _releaseDevice = (delegate* unmanaged[Cdecl]<nint, void>)F("rtcReleaseDevice");
        _newScene = (delegate* unmanaged[Cdecl]<nint, nint>)F("rtcNewScene"); _releaseScene = (delegate* unmanaged[Cdecl]<nint, void>)F("rtcReleaseScene");
        _commitScene = (delegate* unmanaged[Cdecl]<nint, void>)F("rtcCommitScene"); _setSceneBuildQuality = (delegate* unmanaged[Cdecl]<nint, int, void>)F("rtcSetSceneBuildQuality");
        _attachGeometryById = (delegate* unmanaged[Cdecl]<nint, nint, uint, void>)F("rtcAttachGeometryByID");
        _newGeometry = (delegate* unmanaged[Cdecl]<nint, int, nint>)F("rtcNewGeometry"); _releaseGeometry = (delegate* unmanaged[Cdecl]<nint, void>)F("rtcReleaseGeometry");
        _commitGeometry = (delegate* unmanaged[Cdecl]<nint, void>)F("rtcCommitGeometry");
        _setSharedBuffer = (delegate* unmanaged[Cdecl]<nint, int, uint, int, void*, nuint, nuint, nuint, void>)F("rtcSetSharedGeometryBuffer");
        _setInstancedScene = (delegate* unmanaged[Cdecl]<nint, nint, void>)F("rtcSetGeometryInstancedScene");
        _setTransform = (delegate* unmanaged[Cdecl]<nint, uint, int, void*, void>)F("rtcSetGeometryTransform");
        _intersect1 = (delegate* unmanaged[Cdecl]<nint, RayHit*, void*, void>)F("rtcIntersect1");
        _deviceError = (delegate* unmanaged[Cdecl]<nint, int>)F("rtcGetDeviceError"); _deviceProperty = (delegate* unmanaged[Cdecl]<nint, int, nint>)F("rtcGetDeviceProperty");
    }

    /// <summary>Embree's own version, e.g. 40500 for 4.5.0 (0 when it is not loaded).</summary>
    public static int Version { get; private set; }

    /// <summary>One Embree device and the scenes built on it; every call that makes something checks the device's error and throws with it.</summary>
    public sealed class World : IDisposable
    {
        private nint _device; private readonly List<nint> _scenes = [];
        private readonly List<nint> _memory = [];

        public World()
        {
            if (!TryLoad(out var e)) throw new InvalidOperationException(e);
            _device = _newDevice(null); Check("device");
            Version = (int)_deviceProperty(_device, 0);
        }

        private void Check(string what) { int code = _deviceError(_device); if (code != 0) throw new InvalidOperationException($"Embree: {what} failed (error {code})"); }

        /// <summary>Native memory that lives as long as the world (Embree reads the shared buffers in place), 16-aligned.</summary>
        public void* Allocate(long bytes) { void* p = NativeMemory.AlignedAlloc((nuint)bytes, 16); NativeMemory.Clear(p, (nuint)bytes); _memory.Add((nint)p); return p; }

        /// <summary>A scene of one triangle mesh: <paramref name="vertices"/> (16 bytes each, x y z and padding) and <paramref name="indices"/> (three a triangle).</summary>
        public nint Mesh(float* vertices, int vertexCount, uint* indices, int triangleCount)
        {
            nint geometry = _newGeometry(_device, GeometryTriangle);
            _setSharedBuffer(geometry, BufferVertex, 0, FormatFloat3, vertices, 0, 16, (nuint)vertexCount);
            _setSharedBuffer(geometry, BufferIndex, 0, FormatUint3, indices, 0, 12, (nuint)triangleCount);
            _commitGeometry(geometry);
            nint scene = _newScene(_device); _scenes.Add(scene); _setSceneBuildQuality(scene, QualityHigh);
            _attachGeometryById(scene, geometry, 0); _releaseGeometry(geometry); _commitScene(scene); Check("mesh scene");
            return scene;
        }

        /// <summary>The top scene: instance <c>i</c> is <paramref name="meshes"/>[i] placed by the 3 by 4 column-major matrix at <paramref name="transforms"/>[12 * i].</summary>
        public nint Instances(nint[] meshes, float[] transforms)
        {
            nint top = _newScene(_device); _scenes.Add(top); _setSceneBuildQuality(top, QualityHigh);
            fixed (float* m = transforms)
                for (int i = 0; i < meshes.Length; i++)
                {
                    nint inst = _newGeometry(_device, GeometryInstance); _setInstancedScene(inst, meshes[i]);
                    _setTransform(inst, 0, FormatFloat3x4ColumnMajor, m + 12 * i); _commitGeometry(inst);
                    _attachGeometryById(top, inst, (uint)i); _releaseGeometry(inst);
                }
            _commitScene(top); Check("top scene");
            return top;
        }

        public static void Intersect(nint scene, RayHit* rayHit) => _intersect1(scene, rayHit, null);

        public void Dispose()
        {
            foreach (var s in _scenes) _releaseScene(s); _scenes.Clear();
            if (_device != 0) { _releaseDevice(_device); _device = 0; }
            foreach (var p in _memory) NativeMemory.AlignedFree((void*)p); _memory.Clear();
        }
    }
}
