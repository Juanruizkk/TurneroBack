namespace TurneroApp.Application.Utilities;

/// <summary>
/// Los teléfonos llegan en formatos distintos ("5493511234567", "351-1234567"). Para reconocer a un cliente
/// se comparan los últimos 10 dígitos (código de área + número en Argentina).
/// </summary>
public static class TelefonoHelper
{
    public static string? UltimosDiez(string? telefono)
    {
        var digitos = new string((telefono ?? "").Where(char.IsDigit).ToArray());
        return digitos.Length < 10 ? null : digitos[^10..];
    }
}
