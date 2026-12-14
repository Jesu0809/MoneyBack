using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;
using MoneyBack.Api.Config;

namespace MoneyBack.Api.Services;

/// <summary>
/// Interfaz para poder cambiar el SMTP real por uno falso en las pruebas:
/// ninguna prueba debe mandar correos de verdad.
/// </summary>
public interface IEnviadorCorreo
{
    bool Configurado { get; }
    Task EnviarAsync(string para, string asunto, string texto, CancellationToken ct = default);
}

public class SmtpEnviadorCorreo(IOptions<CorreoOptions> opciones) : IEnviadorCorreo
{
    private CorreoOptions Opciones => opciones.Value;

    public bool Configurado => Opciones.Configurado;

    public async Task EnviarAsync(string para, string asunto, string texto, CancellationToken ct = default)
    {
        var remitente = string.IsNullOrWhiteSpace(Opciones.Remitente) ? Opciones.Usuario : Opciones.Remitente;

        using var mensaje = new MailMessage(new MailAddress(remitente, "MoneyBack"), new MailAddress(para))
        {
            Subject = asunto,
            Body = texto,
            IsBodyHtml = false
        };

        // Un SmtpClient por envío: no es seguro compartirlo entre hilos, y se
        // manda un correo cada tanto, no miles por segundo.
        using var cliente = new SmtpClient(Opciones.Servidor, Opciones.Puerto)
        {
            EnableSsl = true,
            Credentials = new NetworkCredential(Opciones.Usuario, Opciones.Clave),
            Timeout = 20_000
        };

        await cliente.SendMailAsync(mensaje, ct);
    }
}
