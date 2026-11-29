using System.Runtime.CompilerServices; using System.Runtime.Intrinsics; using System.Runtime.Intrinsics.X86;
namespace Mazesta.Diagnostics.Cpu.Cfd;

/// <summary>The vector width the solver's kernel runs on.</summary>
public enum LbmWidth { Scalar, Avx2, Avx512 }

/// <summary>
/// A few cells side by side, so the one kernel is written once for AVX-512, AVX2 and plain floats. Every operation is a single IEEE
/// rounding (the fused multiply-add too), so all three give the same bits: the scalar run is the reference the others are checked against.
/// </summary>
internal unsafe interface ILane<T> where T : unmanaged, ILane<T>
{
    static abstract int Width { get; }
    static abstract T Load(float* p);
    static abstract T Of(float v);
    void Store(float* p);
    static abstract T operator +(T a, T b);
    static abstract T operator -(T a, T b);
    static abstract T operator *(T a, T b);
    static abstract T operator /(T a, T b);
    static abstract T Sqrt(T a);
    /// <summary>a·b + c, rounded once.</summary>
    static abstract T MulAdd(T a, T b, T c);
    /// <summary>The lanes whose cell is solid (a byte of 0 or 1 a cell).</summary>
    static abstract T Mask(byte* solid);
    static abstract T Pick(T mask, T whenSet, T otherwise);
}

internal readonly unsafe struct Lane1(float v) : ILane<Lane1>
{
    private readonly float _v = v;
    public static int Width => 1;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane1 Load(float* p) => new(*p);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane1 Of(float v) => new(v);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public void Store(float* p) => *p = _v;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane1 operator +(Lane1 a, Lane1 b) => new(a._v + b._v);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane1 operator -(Lane1 a, Lane1 b) => new(a._v - b._v);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane1 operator *(Lane1 a, Lane1 b) => new(a._v * b._v);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane1 operator /(Lane1 a, Lane1 b) => new(a._v / b._v);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane1 Sqrt(Lane1 a) => new(MathF.Sqrt(a._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane1 MulAdd(Lane1 a, Lane1 b, Lane1 c) => new(MathF.FusedMultiplyAdd(a._v, b._v, c._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane1 Mask(byte* solid) => new(*solid);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane1 Pick(Lane1 mask, Lane1 whenSet, Lane1 otherwise) => mask._v != 0 ? whenSet : otherwise;
}

internal readonly unsafe struct Lane8(Vector256<float> v) : ILane<Lane8>
{
    private readonly Vector256<float> _v = v;
    public static int Width => 8;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane8 Load(float* p) => new(Avx.LoadVector256(p));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane8 Of(float v) => new(Vector256.Create(v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public void Store(float* p) => Avx.Store(p, _v);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane8 operator +(Lane8 a, Lane8 b) => new(Avx.Add(a._v, b._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane8 operator -(Lane8 a, Lane8 b) => new(Avx.Subtract(a._v, b._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane8 operator *(Lane8 a, Lane8 b) => new(Avx.Multiply(a._v, b._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane8 operator /(Lane8 a, Lane8 b) => new(Avx.Divide(a._v, b._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane8 Sqrt(Lane8 a) => new(Avx.Sqrt(a._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane8 MulAdd(Lane8 a, Lane8 b, Lane8 c) => new(Fma.MultiplyAdd(a._v, b._v, c._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane8 Mask(byte* solid) => new(Avx2.CompareGreaterThan(Avx2.ConvertToVector256Int32(solid), Vector256<int>.Zero).AsSingle());
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane8 Pick(Lane8 mask, Lane8 whenSet, Lane8 otherwise) => new(Avx.BlendVariable(otherwise._v, whenSet._v, mask._v));
}

internal readonly unsafe struct Lane16(Vector512<float> v) : ILane<Lane16>
{
    private readonly Vector512<float> _v = v;
    public static int Width => 16;
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane16 Load(float* p) => new(Avx512F.LoadVector512(p));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane16 Of(float v) => new(Vector512.Create(v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public void Store(float* p) => Avx512F.Store(p, _v);
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane16 operator +(Lane16 a, Lane16 b) => new(Avx512F.Add(a._v, b._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane16 operator -(Lane16 a, Lane16 b) => new(Avx512F.Subtract(a._v, b._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane16 operator *(Lane16 a, Lane16 b) => new(Avx512F.Multiply(a._v, b._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane16 operator /(Lane16 a, Lane16 b) => new(Avx512F.Divide(a._v, b._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane16 Sqrt(Lane16 a) => new(Avx512F.Sqrt(a._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane16 MulAdd(Lane16 a, Lane16 b, Lane16 c) => new(Avx512F.FusedMultiplyAdd(a._v, b._v, c._v));
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane16 Mask(byte* solid) => new(Vector512.GreaterThan(Avx512F.ConvertToVector512Int32(Vector128.Load(solid)), Vector512<int>.Zero).AsSingle());
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static Lane16 Pick(Lane16 mask, Lane16 whenSet, Lane16 otherwise) => new(Vector512.ConditionalSelect(mask._v, whenSet._v, otherwise._v));
}
