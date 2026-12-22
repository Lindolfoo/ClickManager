using System.Net;
using System.Net.Mail;

namespace ClickManager.Api.Infra;

/// <summary>Endereços públicos e envio de e-mail (seções "App" e "Email" da configuração).</summary>
public sealed class OpcoesApp
{
    public const string Secao = "App";

    /// <summary>Endereço do painel web, usado nos links enviados por e-mail e compartilhados.</summary>
    public string UrlPainel { get; set; } = "http://localhost:5500";
}

public sealed class OpcoesEmail
{
    public const string Secao = "Email";

    /// <summary>Vazio: nenhum e-mail sai do servidor e o conteúdo vai para o log (desenvolvimento).</summary>
    public string Servidor { get; set; } = string.Empty;
    public int Porta { get; set; } = 587;
    public bool UsarSsl { get; set; } = true;
    public string Usuario { get; set; } = string.Empty;
    public string Senha { get; set; } = string.Empty;
    public string Remetente { get; set; } = "nao-responda@clickmanager.com.br";
    public string NomeRemetente { get; set; } = "Click Manager";

    /// <summary>Quem recebe os avisos de novos interessados da página pública.</summary>
    public string EmailAdministrador { get; set; } = string.Empty;
}

public interface IEnviadorEmail
{
    Task EnviarAsync(string para, string assunto, string corpoTexto, CancellationToken ct);
}

public sealed partial class EnviadorEmail(OpcoesEmail opcoes, ILogger<EnviadorEmail> log) : IEnviadorEmail
{
    public async Task EnviarAsync(string para, string assunto, string corpoTexto, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(opcoes.Servidor))
        {
            // Sem servidor configurado (desenvolvimento): o conteúdo vai para o
            // log, de onde o link de redefinição pode ser copiado.
            EmailNaoEnviado(log, para, assunto, corpoTexto);
            return;
        }

        using var mensagem = new MailMessage
        {
            From = new MailAddress(opcoes.Remetente, opcoes.NomeRemetente),
            Subject = assunto,
            Body = corpoTexto,
            IsBodyHtml = false,
        };
        mensagem.To.Add(para);

        using var cliente = new SmtpClient(opcoes.Servidor, opcoes.Porta)
        {
            EnableSsl = opcoes.UsarSsl,
            Credentials = string.IsNullOrEmpty(opcoes.Usuario)
                ? null
                : new NetworkCredential(opcoes.Usuario, opcoes.Senha),
        };

        await cliente.SendMailAsync(mensagem, ct);
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "E-mail não enviado (Email:Servidor vazio). Para: {Para} | Assunto: {Assunto}\n{Corpo}")]
    private static partial void EmailNaoEnviado(ILogger logger, string para, string assunto, string corpo);
}
