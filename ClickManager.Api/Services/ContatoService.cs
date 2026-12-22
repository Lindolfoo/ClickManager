using ClickManager.Api.Data;
using ClickManager.Api.Domain;
using ClickManager.Api.Infra;
using ClickManager.Contracts.Requests;

namespace ClickManager.Api.Services;

/// <summary>Formulário da página pública: registra o interessado e avisa o administrador.</summary>
public interface IContatoService
{
    Task RegistrarAsync(ContatoRequest requisicao, CancellationToken ct);
}

public sealed partial class ContatoService(
    AppDbContext contexto, IEnviadorEmail email, OpcoesEmail opcoesEmail, ILogger<ContatoService> log)
    : IContatoService
{
    public async Task RegistrarAsync(ContatoRequest requisicao, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(requisicao);

        var lead = new Lead(requisicao.Nome, requisicao.Email.Trim().ToLowerInvariant(),
                            string.IsNullOrWhiteSpace(requisicao.Telefone) ? null : requisicao.Telefone.Trim(),
                            requisicao.Plano,
                            string.IsNullOrWhiteSpace(requisicao.Mensagem) ? null : requisicao.Mensagem.Trim());

        contexto.Leads.Add(lead);
        await contexto.SaveChangesAsync(ct);

        if (string.IsNullOrWhiteSpace(opcoesEmail.EmailAdministrador))
            return;

        // O interessado já está gravado: falha no e-mail não pode perder o contato.
        try
        {
            await email.EnviarAsync(opcoesEmail.EmailAdministrador, $"Novo interessado: {lead.Nome}",
                $"""
                Nome: {lead.Nome}
                E-mail: {lead.Email}
                Telefone: {lead.Telefone ?? "—"}
                Plano: {lead.Plano?.ToString() ?? "—"}

                {lead.Mensagem}
                """, ct);
        }
        catch (Exception ex) when (ex is System.Net.Mail.SmtpException or InvalidOperationException)
        {
            FalhaAviso(log, ex, lead.Id);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Aviso do interessado {LeadId} não foi enviado por e-mail.")]
    private static partial void FalhaAviso(ILogger logger, Exception ex, long leadId);
}
