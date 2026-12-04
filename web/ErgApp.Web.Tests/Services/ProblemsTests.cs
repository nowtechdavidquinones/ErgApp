using ErgApp.Contracts.V1.Accounts;
using ErgApp.Web.Services;
using ErgApp.Web.Tests.Support;

namespace ErgApp.Web.Tests.Services;

public sealed class ProblemsTests
{
    [Fact]
    public void TheServersCodes_AreSaidInWords()
    {
        using Panel panel = new();
        Assert.Equal("Correo o contraseña incorrectos.", Problems.Of(new ApiException(401, ErrorCodes.InvalidCredentials, [])));
        Assert.Equal("El panel web es para coaches y gestores de un box. Los atletas entrenan desde la app.", Problems.Of(new ApiException(403, ErrorCodes.WebStaffOnly, [])));
        Assert.Equal("Revisa el WOD: el título, ese día ya tiene WOD del día.", Problems.Of(new ApiException(400, ErrorCodes.InvalidWod, ["title", "daily_taken"])));
    }

    [Fact]
    public void WithoutACode_TheStatusDecides()
    {
        using Panel panel = new();
        Assert.Equal("Demasiadas peticiones seguidas. Espera un momento.", Problems.Of(new ApiException(429, null, [])));
        Assert.Equal("El servidor no lo ha aceptado (502).", Problems.Of(new ApiException(502, null, [])));
        Assert.Equal("No hay conexión con el servidor. Revisa la red y vuelve a probar.", Problems.Of(new HttpRequestException("down")));
    }
}
