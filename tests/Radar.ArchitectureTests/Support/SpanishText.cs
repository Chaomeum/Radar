using System.Text;
using System.Text.RegularExpressions;

namespace Radar.ArchitectureTests.Support;

/// <summary>Detects Spanish in text: accented letters, the inverted punctuation of Spanish, and a list of Spanish words that are not English words.</summary>
internal static partial class SpanishText
{
    private static readonly HashSet<string> Words = new(
        """
        que para los las del una por como desde sin cada pero tambien cuando donde sobre entre hasta segun tiene tienen debe deben puede pueden
        cliente clientes busqueda busquedas resultado resultados consulta consultas fuente fuentes sancion sanciones personas empresa empresas
        nombre nombres documento documentos fecha fechas estado condicion razon domicilio actividad actividades padron padrones constancia
        noticias noticia usuario usuarios proyecto proyectos servicio servicios entonces ademas aunque porque mientras siempre nunca todos todas
        ninguno ninguna alguno alguna otro otra otros otras este esta estos estas ese esa eso aquel hacia mediante durante antes despues luego
        encontrado encontrada vigente fallo errores aviso vacio vacia obligatorio obligatoria invalido invalida valido valida registro
        registros archivo archivos carpeta contenido ruta cuenta cuentas solicitud respuesta respuestas enviado enviada creado creada borrado
        """.Split([' ', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries),
        StringComparer.Ordinal);

    [GeneratedRegex(@"[áéíóúñÁÉÍÓÚÑ¿¡ü]")]
    private static partial Regex Accented();

    [GeneratedRegex(@"[A-Za-z]+")]
    private static partial Regex Word();

    [GeneratedRegex(@"\\u([0-9a-fA-F]{4})")]
    private static partial Regex UnicodeEscape();

    /// <summary>The first Spanish evidence in the text (an accent or a Spanish word), or <c>null</c> when it reads as English.</summary>
    public static string? Find(string text)
    {
        var decoded = UnicodeEscape().Replace(text, match => ((char)Convert.ToInt32(match.Groups[1].Value, 16)).ToString());
        var accent = Accented().Match(decoded);
        if (accent.Success)
        {
            return accent.Value;
        }

        foreach (Match word in Word().Matches(SplitCamelCase(decoded)))
        {
            var lower = word.Value.ToLowerInvariant();
            if (Words.Contains(lower))
            {
                return lower;
            }
        }

        return null;
    }

    private static string SplitCamelCase(string text)
    {
        var builder = new StringBuilder(text.Length + 8);
        for (var i = 0; i < text.Length; i++)
        {
            if (i > 0 && char.IsUpper(text[i]) && char.IsLower(text[i - 1]))
            {
                builder.Append(' ');
            }

            builder.Append(text[i]);
        }

        return builder.ToString();
    }
}
