using FluentAssertions;
using TurneroApp.Application.Utilities;
using Xunit;

namespace TurneroApp.Tests.Services;

public class ClaveIntegracionGeneradorTests
{
    [Fact]
    public void La_clave_tiene_prefijo_y_es_distinta_cada_vez()
    {
        var a = ClaveIntegracionGenerador.Generar();
        var b = ClaveIntegracionGenerador.Generar();
        a.Should().StartWith("tk_").And.HaveLength(46);   // "tk_" + 43 de 32 bytes en base64url
        a.Should().NotBe(b);
        a.Should().MatchRegex("^tk_[A-Za-z0-9_-]+$");
    }

    [Fact]
    public void El_hash_es_siempre_el_mismo_para_la_misma_clave_y_no_contiene_la_clave()
    {
        var clave = ClaveIntegracionGenerador.Generar();
        var h = ClaveIntegracionGenerador.Hash(clave);
        h.Should().Be(ClaveIntegracionGenerador.Hash(clave));
        h.Should().MatchRegex("^[0-9a-f]{64}$");
        h.Should().NotContain(clave[3..]);
    }

    [Fact]
    public void Ultimos4_devuelve_el_final_de_la_clave() =>
        ClaveIntegracionGenerador.Ultimos4("tk_abcdefXYZ9").Should().Be("XYZ9");
}
