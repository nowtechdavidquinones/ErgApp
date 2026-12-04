using ErgApp.Contracts.V1.Accounts;

namespace ErgApp.Web.Services;

/// <summary>What the panel says when the server refuses something, in the words the app uses.</summary>
public static class Texts
{
    public static string Of(Exception exception) => exception switch
    {
        ApiException problem => Of(problem),
        HttpRequestException => "No hay conexión con el servidor. Revisa la red y vuelve a probar.",
        _ => "Algo ha fallado. Vuelve a probar.",
    };

    public static string Of(ApiException problem) => problem.Code switch
    {
        ErrorCodes.InvalidCredentials => "Correo o contraseña incorrectos.",
        ErrorCodes.LockedOut => "Demasiados intentos. Espera unos minutos y vuelve a probar.",
        ErrorCodes.Blocked => "Esta cuenta está bloqueada.",
        ErrorCodes.WebStaffOnly => "El panel web es para coaches y gestores de un box. Los atletas entrenan desde la app.",
        ErrorCodes.WeakPassword => "La contraseña nueva tiene que tener al menos 10 caracteres y no ser fácil de adivinar.",
        ErrorCodes.InvalidCode => "Ese código no es válido o ha caducado.",
        ErrorCodes.MustChangePassword => "Primero cambia la contraseña temporal.",
        ErrorCodes.Forbidden => "No tienes permiso para hacer esto en este box.",
        ErrorCodes.NotFound => "No existe o ya no está.",
        ErrorCodes.InvalidWod => "Revisa el WOD: " + string.Join(", ", problem.Details.Select(Field)) + ".",
        ErrorCodes.WodHasResults => "Alguien ya ha hecho este WOD: solo se pueden cambiar el título, las notas o alargar el cierre.",
        ErrorCodes.InvalidLive => "Ese directo no se puede abrir así. Revisa el WOD y la forma de salir.",
        ErrorCodes.LiveFull => "El directo está lleno.",
        ErrorCodes.LiveState => "Ese paso no toca ahora en el directo.",
        ErrorCodes.LiveClosed => "Este directo ya está cerrado.",
        ErrorCodes.BoxSuspended => "Este box está suspendido.",
        ErrorCodes.SuspendedInBox => "Estás suspendido en este box.",
        ErrorCodes.ReasonRequired => "Hace falta un motivo.",
        _ when problem.Status == 429 => "Demasiadas peticiones seguidas. Espera un momento.",
        _ when problem.Status == 401 => "La sesión ha caducado. Vuelve a entrar.",
        _ => $"El servidor no lo ha aceptado ({problem.Code ?? problem.Status.ToString(System.Globalization.CultureInfo.InvariantCulture)}).",
    };

    private static string Field(string field) => field switch
    {
        "title" => "el título",
        "day" => "el día",
        "segments" => "los tramos",
        "window" => "cuándo abre y cierra",
        "daily_taken" => "ese día ya tiene WOD del día",
        "pace" => "el ritmo objetivo",
        "power" => "la potencia objetivo",
        "stroke_rate" => "la cadencia objetivo",
        "stroke_rate_cap" => "el tope de cadencia",
        "time_cap" => "el tiempo límite",
        "activity" => "un tramo sin máquina",
        "machine" => "la máquina de un tramo",
        "target" => "el objetivo de un tramo",
        "rest" => "un descanso",
        "note" => "una nota (máximo 200 caracteres)",
        "description" => "las notas",
        "kind" => "si es diario o extra",
        "attempts" => "los intentos",
        "scoring" => "la puntuación",
        "segment_count" => "el número de tramos",
        _ => field,
    };
}
