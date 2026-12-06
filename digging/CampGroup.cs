using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Группа людей (стол или костёр). Вариант меняется случайно в конце цикла;
/// при смене числа людей переключаемся сразу, сохраняя номер кадра —
/// огонь и лампа в кадре t у всех вариантов одинаковые.
/// </summary>
public partial class CampGroup : Sprite2D
{
    private Dictionary<int, List<Texture2D[]>> _idle = new();
    private Dictionary<int, List<Texture2D[]>> _celebrate = new();
    private float _frameTime = 0.125f;
    private readonly Random _rng = new Random();

    private int _count = -1;
    private bool _celebrating;
    private Texture2D[] _current;
    private int _frame;
    private float _acc;

    public CampGroup() { }

    public void Init(Dictionary<int, List<Texture2D[]>> idle, Dictionary<int, List<Texture2D[]>> celebrate, float fps)
    {
        _idle = idle;
        _celebrate = celebrate;
        _frameTime = 1f / fps;
    }

    public void SetCount(int n)
    {
        n = Available(n);
        if (n == _count) return;
        _count = n;
        PickVariant(keepFrame: true);
    }

    public void SetCelebrating(bool on)
    {
        if (_celebrating == on) return;
        _celebrating = on;
        PickVariant(keepFrame: true);
    }

    /// <summary>Если для n анимаций нет — ближайшее меньшее число, для которого есть.</summary>
    private int Available(int n)
    {
        for (int i = n; i >= 0; i--)
            if (_idle.ContainsKey(i)) return i;
        return -1;
    }

    private void PickVariant(bool keepFrame)
    {
        List<Texture2D[]> list = null;
        // Праздничная анимация — только если она есть для этого числа людей
        if (_celebrating && _celebrate.TryGetValue(_count, out var cel)) list = cel;
        else if (_count >= 0) _idle.TryGetValue(_count, out list);

        if (list == null || list.Count == 0) { _current = null; Texture = null; return; }

        _current = list[_rng.Next(list.Count)];
        if (!keepFrame) _frame = 0;
        _frame = Mathf.Clamp(_frame, 0, _current.Length - 1);
        Texture = _current[_frame];
    }

    public override void _Process(double delta)
    {
        if (_current == null) return;
        _acc += (float)delta;
        while (_acc >= _frameTime)
        {
            _acc -= _frameTime;
            _frame++;
            if (_frame >= _current.Length)
            {
                _frame = 0;
                PickVariant(keepFrame: false); // конец цикла — все варианты в исходной позе
            }
        }
        Texture = _current[_frame];
    }
}
