using FluentAssertions;
using TurneroApp.Application.Utilities;
using Xunit;

namespace TurneroApp.Tests.Services;

public class TelefonoHelperTests
{
    [Theory]
    [InlineData("5493511234567", "3511234567")]     // WhatsApp: 54 9 + área + número
    [InlineData("+54 9 351 123-4567", "3511234567")]
    [InlineData("0351 15 123 4567", "1151234567")]  // el 15 no se interpreta: el bot pide el número sin 0 ni 15
    [InlineData("351-1234567", "3511234567")]
    [InlineData("12345", null)]                     // muy corto: no sirve para identificar
    [InlineData("", null)]
    public void UltimosDiez(string telefono, string? esperado) =>
        TelefonoHelper.UltimosDiez(telefono).Should().Be(esperado);
}
