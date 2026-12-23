// Ported from The Powder Toy (GPL-3.0), src/simulation/gravity/Fft.cpp, with a Fourier transform of its own in place of
// FFTW. See LICENSE.txt.

using System.Threading;
using System.Threading.Tasks;
using static Content.Client._WG.PowderToy.Engine.PowderConfig;

namespace Content.Client._WG.PowderToy.Engine;

/// <summary>
/// Newtonian gravity: every cell with mass pulls on every other. It is worked out on another thread while the tick
/// runs, so a tick feels the masses of the one before.
/// </summary>
public sealed class PowderGravity
{
    // Twice the map's size or more, so that gravity doesn't wrap round, and powers of two.
    private const int Width = 512;
    private const int Height = 256;

    private readonly object _lock = new();
    private readonly double[] _real = new double[Width * Height];
    private readonly double[] _imaginary = new double[Width * Height];
    private readonly double[] _kernelReal = new double[Width * Height];
    private readonly double[] _kernelImaginary = new double[Width * Height];
    private readonly PowderFourier _rows = new(Width);
    private readonly PowderFourier _columns = new(Height);

    private float[] _mass = new float[CellCount];
    private readonly bool[] _mask = new bool[CellCount];
    private float[] _forceX = new float[CellCount];
    private float[] _forceY = new float[CellCount];
    private bool _working;
    private bool _hasResult;
    private Exception? _error;

    public PowderGravity()
    {
        for (var y = 1 - YCells; y < YCells; y++)
        {
            for (var x = 1 - XCells; x < XCells; x++)
            {
                if (x == 0 && y == 0)
                    continue;

                var distance = Math.Sqrt(x * x + y * y);
                var scale = -GravityStrength / (distance * distance * distance);
                var at = (y & Height - 1) * Width + (x & Width - 1);

                // The two forces are real, so one transform carries both.
                _kernelReal[at] = scale * x;
                _kernelImaginary[at] = scale * y;
            }
        }

        for (var y = 0; y < Height; y++)
        {
            _rows.Transform(_kernelReal, _kernelImaginary, y * Width, 1, false);
        }

        for (var x = 0; x < Width; x++)
        {
            _columns.Transform(_kernelReal, _kernelImaginary, x, Width, false);
        }
    }

    /// <summary>Takes the finished forces and starts on new masses. Does nothing if the masses are the same.</summary>
    public void Exchange(ref float[] forceX, ref float[] forceY, ref float[] mass, bool[] mask, bool force)
    {
        lock (_lock)
        {
            while (_working)
            {
                Monitor.Wait(_lock);
            }

            if (_error != null)
                throw new InvalidOperationException("Gravity failed", _error);
        }

        if (_hasResult)
        {
            _hasResult = false;
            (forceX, _forceX) = (_forceX, forceX);
            (forceY, _forceY) = (_forceY, forceY);
        }

        if (!force && Same(mass, mask))
            return;

        _hasResult = true;
        (mass, _mass) = (_mass, mass);
        Array.Copy(mask, _mask, CellCount);
        _working = true;
        Task.Run(Run);
    }

    private bool Same(float[] mass, bool[] mask)
    {
        for (var c = 0; c < CellCount; c++)
        {
            if (mass[c] != _mass[c] || mask[c] != _mask[c])
                return false;
        }

        return true;
    }

    private void Run()
    {
        Exception? error = null;
        try
        {
            Work();
        }
        catch (Exception e)
        {
            error = e;
        }

        lock (_lock)
        {
            _error = error;
            _working = false;
            Monitor.PulseAll(_lock);
        }
    }

    private void Work()
    {
        Array.Clear(_real);
        Array.Clear(_imaginary);
        for (var y = 0; y < YCells; y++)
        {
            for (var x = 0; x < XCells; x++)
            {
                var c = y * XCells + x;
                if (_mask[c])
                    _real[y * Width + x] = _mass[c];
            }

            _rows.Transform(_real, _imaginary, y * Width, 1, false);
        }

        for (var x = 0; x < Width; x++)
        {
            _columns.Transform(_real, _imaginary, x, Width, false);
            for (var at = x; at < Width * Height; at += Width)
            {
                var real = _real[at];
                var imaginary = _imaginary[at];
                _real[at] = real * _kernelReal[at] - imaginary * _kernelImaginary[at];
                _imaginary[at] = real * _kernelImaginary[at] + imaginary * _kernelReal[at];
            }

            _columns.Transform(_real, _imaginary, x, Width, true);
        }

        for (var y = 0; y < YCells; y++)
        {
            _rows.Transform(_real, _imaginary, y * Width, 1, true);
            for (var x = 0; x < XCells; x++)
            {
                var c = y * XCells + x;
                var at = y * Width + x;
                _forceX[c] = _mask[c] ? (float) (_real[at] / (Width * Height)) : 0;
                _forceY[c] = _mask[c] ? (float) (_imaginary[at] / (Width * Height)) : 0;
            }
        }
    }
}

/// <summary>A fast Fourier transform of a fixed power of two, unscaled.</summary>
public sealed class PowderFourier
{
    private readonly int _size;
    private readonly int[] _reversed;
    private readonly double[] _cos;
    private readonly double[] _sin;
    private readonly double[] _real;
    private readonly double[] _imaginary;

    public PowderFourier(int size)
    {
        _size = size;
        _reversed = new int[size];
        _cos = new double[size / 2];
        _sin = new double[size / 2];
        _real = new double[size];
        _imaginary = new double[size];

        for (var i = 1; i < size; i++)
        {
            _reversed[i] = _reversed[i >> 1] >> 1 | ((i & 1) != 0 ? size >> 1 : 0);
        }

        for (var i = 0; i < size / 2; i++)
        {
            _cos[i] = Math.Cos(2 * Math.PI * i / size);
            _sin[i] = Math.Sin(2 * Math.PI * i / size);
        }
    }

    /// <summary>Transforms the numbers from <paramref name="start"/>, <paramref name="step"/> apart, in place.</summary>
    public void Transform(double[] real, double[] imaginary, int start, int step, bool inverse)
    {
        var re = _real;
        var im = _imaginary;
        var any = false;
        for (var i = 0; i < _size; i++)
        {
            var from = start + _reversed[i] * step;
            re[i] = real[from];
            im[i] = imaginary[from];
            any |= re[i] != 0 || im[i] != 0;
        }

        if (!any)
            return;

        for (var half = 1; half < _size; half *= 2)
        {
            var stride = _size / (half * 2);
            for (var block = 0; block < _size; block += half * 2)
            {
                for (var i = 0; i < half; i++)
                {
                    var cos = _cos[i * stride];
                    var sin = inverse ? _sin[i * stride] : -_sin[i * stride];
                    var a = block + i;
                    var b = a + half;
                    var r = re[b] * cos - im[b] * sin;
                    var m = re[b] * sin + im[b] * cos;
                    re[b] = re[a] - r;
                    im[b] = im[a] - m;
                    re[a] += r;
                    im[a] += m;
                }
            }
        }

        for (var i = 0; i < _size; i++)
        {
            real[start + i * step] = re[i];
            imaginary[start + i * step] = im[i];
        }
    }
}
