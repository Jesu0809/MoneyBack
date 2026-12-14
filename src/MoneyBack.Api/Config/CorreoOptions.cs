namespace MoneyBack.Api.Config;

/// <summary>
/// Servidor SMTP con el que la app manda los códigos para recuperar la
/// contraseña. Con Gmail: smtp.gmail.com, puerto 587 y una "contraseña de
/// aplicación" (no la clave normal de la cuenta, que Google rechaza).
///
/// Si falta algo, la recuperación por correo se apaga sola y la pantalla
/// ofrece las claves de recuperación: mejor eso que aceptar el pedido y que
/// el correo nunca llegue.
/// </summary>
public class CorreoOptions
{
    public const string SectionName = "Correo";

    public string Servidor { get; set; } = string.Empty;
    public int Puerto { get; set; } = 587;
    public string Usuario { get; set; } = string.Empty;
    public string Clave { get; set; } = string.Empty;

    /// <summary>Dirección que aparece como remitente. Si se deja vacía, se usa <see cref="Usuario"/>.</summary>
    public string Remitente { get; set; } = string.Empty;

    public bool Configurado =>
        !string.IsNullOrWhiteSpace(Servidor) &&
        !string.IsNullOrWhiteSpace(Usuario) &&
        !string.IsNullOrWhiteSpace(Clave);
}
