namespace PDFReader.Services;

/// <summary>
/// Pasar de pagina con un arrastre vertical rapido cuando la pagina ya estaba en su borde: abajo del
/// todo, un golpe hacia arriba lleva a la siguiente; arriba del todo, uno hacia abajo, a la anterior.
/// Tiene que empezar ya en el borde: el arrastre que solo llega a el se queda en desplazar la pagina,
/// para que leer hasta el final no la cambie sin querer. Uno lento tampoco la cambia.
/// Fuera de la pagina para poder probarlo sin dispositivo (constitucion, General 8.6).
/// </summary>
public sealed class PageFlick
{
    /// <summary>Recorrido vertical minimo, en dips.</summary>
    public const double MinDistance = 40;

    /// <summary>Velocidad minima al soltar, en dips por milisegundo (600 dips/s).</summary>
    public const double MinSpeed = 0.6;

    /// <summary>Cuanto mas vertical que horizontal tiene que ser (lo horizontal ya pasa pagina por su lado).</summary>
    public const double Dominance = 1.3;

    /// <summary>La velocidad es la de los ultimos milisegundos: la de soltar, no la media de todo el gesto.</summary>
    public const long SpeedWindowMs = 100;

    /// <summary>Margen para dar la pagina por pegada a su borde (dips).</summary>
    public const double EdgeTolerance = 1;

    private readonly List<(long Time, double Y)> _samples = [];
    private bool _atTop;
    private bool _atBottom;

    /// <summary>
    /// Empieza un gesto. <paramref name="translationY"/> es donde esta la pagina: +<paramref name="maxTranslationY"/>
    /// con su parte de arriba a la vista y -<paramref name="maxTranslationY"/> con la de abajo. Una que
    /// cabe entera esta a la vez arriba y abajo.
    /// </summary>
    public void Start(double translationY, double maxTranslationY, long now)
    {
        _atTop = translationY >= maxTranslationY - EdgeTolerance;
        _atBottom = translationY <= -maxTranslationY + EdgeTolerance;
        _samples.Clear();
        _samples.Add((now, 0));
    }

    /// <summary>Apunta por donde va el dedo (<paramref name="totalY"/> desde el inicio del gesto).</summary>
    public void Move(double totalY, long now)
    {
        _samples.Add((now, totalY));

        // Basta una muestra anterior a la ventana como punto de partida de la velocidad.
        while (_samples.Count > 2 && _samples[1].Time <= now - SpeedWindowMs)
            _samples.RemoveAt(0);
    }

    /// <summary>Dips por milisegundo al final del gesto; negativa hacia arriba. 0 si no hay tiempo que medir.</summary>
    public double Speed()
    {
        if (_samples.Count < 2)
            return 0;

        var (firstTime, firstY) = _samples[0];
        var (lastTime, lastY) = _samples[^1];
        return lastTime > firstTime ? (lastY - firstY) / (lastTime - firstTime) : 0;
    }

    /// <summary>Al soltar: +1 a la pagina siguiente, -1 a la anterior, 0 nada.</summary>
    public int End(double totalX, double totalY)
    {
        if (Math.Abs(totalY) < MinDistance || Math.Abs(totalY) <= Math.Abs(totalX) * Dominance)
            return 0;

        var speed = Speed();
        if (totalY < 0 && _atBottom && speed <= -MinSpeed)
            return 1;
        if (totalY > 0 && _atTop && speed >= MinSpeed)
            return -1;
        return 0;
    }
}
