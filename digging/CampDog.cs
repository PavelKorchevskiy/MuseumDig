using Godot;
using System;

/// <summary>Собака: 1 → 2 → 3 (несколько раз) → снова 1; на празднике — своя анимация.</summary>
public partial class CampDog : Sprite2D
{
    private Texture2D[][] _cycle = { Array.Empty<Texture2D>(), Array.Empty<Texture2D>(), Array.Empty<Texture2D>() };
    private Texture2D[] _celebrate = Array.Empty<Texture2D>();
    private float _frameTime = 0.125f;
    private readonly Random _rng = new Random();

    private Texture2D[] _current;
    private int _step;          // номер в цикле 1-2-3
    private int _restLeft;      // сколько ещё раз повторить анимацию 3
    private int _frame;
    private float _acc;
    private bool _celebrating;

    public CampDog() { }

    public void Init(Texture2D[] a1, Texture2D[] a2, Texture2D[] a3, Texture2D[] celebrate, float fps)
    {
        _cycle = new[] { a1, a2, a3 };
        _celebrate = celebrate;
        _frameTime = 1f / fps;
        // Начинаем со спокойной анимации 3, а не с середины игры с костью
        _step = 2;
        _restLeft = 1 + _rng.Next(3);
        _current = a3.Length > 0 ? a3 : a1;
        if (_current.Length > 0) Texture = _current[0];
    }

    public void SetCelebrating(bool on)
    {
        _celebrating = on;
        // Праздник начинается из спокойной позы — после текущего цикла
    }

    public override void _Process(double delta)
    {
        if (_current == null || _current.Length == 0) return;
        _acc += (float)delta;
        while (_acc >= _frameTime)
        {
            _acc -= _frameTime;
            _frame++;
            if (_frame >= _current.Length)
            {
                _frame = 0;
                Next();
            }
        }
        Texture = _current[_frame];
    }

    private void Next()
    {
        // (анимации 2 и 3 заканчиваются в той же позе, с которой начинается праздник)
        if (_celebrating && _celebrate.Length > 0 && (_step >= 1 || _current == _celebrate))
        {
            _current = _celebrate;
            return;
        }

        if (_step == 2 && _restLeft > 0)
        {
            _restLeft--;
        }
        else
        {
            _step = (_step + 1) % 3;
            if (_step == 2) _restLeft = 1 + _rng.Next(3);
        }
        if (_cycle[_step].Length > 0) _current = _cycle[_step];
    }
}
