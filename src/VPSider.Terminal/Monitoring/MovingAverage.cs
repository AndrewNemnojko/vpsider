namespace VPSider.Terminal.Monitoring;

public sealed class MovingAverage
{
    private readonly Queue<double> _samples = new();
    private readonly int _windowSize;

    private double _sum;

    public int Count => _samples.Count;

    public int WindowSize => _windowSize;

    public MovingAverage(int windowSize)
    {
        if (windowSize <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(windowSize),
                "Window size must be greater than zero.");
        }

        _windowSize = windowSize;
    }

    public double Add(double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentException(
                "Sample must be a finite number.",
                nameof(value));
        }

        _samples.Enqueue(value);
        _sum += value;

        if (_samples.Count > _windowSize)
        {
            _sum -= _samples.Dequeue();
        }

        return _sum / _samples.Count;
    }

    public void Reset()
    {
        _samples.Clear();
        _sum = 0;
    }
}
