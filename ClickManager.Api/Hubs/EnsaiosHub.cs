using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using System.Security.Claims;

namespace ClickManager.Api.Hubs;

/// <summary>Evento publicado quando um ensaio muda de estado.</summary>
/// <remarks>
/// Carrega apenas o mínimo necessário para a interface reagir. O objeto de
/// domínio nunca é enviado pelo canal: além de expor estrutura interna, ele
/// pode conter dados que o destinatário não tem direito de ver.
/// </remarks>
public sealed record EnsaioAtualizadoEvento(
    long EnsaioId,
    string Status,
    string SituacaoFinanceira,
    DateTimeOffset OcorridoEm);

public sealed record ImagemProcessadaEvento(
    long EnsaioId,
    int TotalProcessadas,
    int TotalEnviadas,
    DateTimeOffset OcorridoEm);

/// <summary>
/// Canal de notificação em tempo real. Cada assinante é colocado em um grupo
/// próprio, de modo que um evento alcance apenas quem tem direito a vê-lo.
/// </summary>
[Authorize]
public sealed class EnsaiosHub : Hub<IClienteEnsaios>
{
    /// <summary>
    /// A autorização ocorre no servidor, antes da entrada no grupo, e o nome
    /// do grupo é derivado do token. Um grupo não é mecanismo de segurança:
    /// se o cliente pudesse escolher em qual entrar, bastaria informar o
    /// identificador de outro assinante para receber os eventos dele.
    /// </summary>
    public override async Task OnConnectedAsync()
    {
        var fotografoId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(fotografoId))
        {
            Context.Abort();
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GrupoDe(fotografoId));
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var fotografoId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);

        if (!string.IsNullOrEmpty(fotografoId))
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, GrupoDe(fotografoId));

        await base.OnDisconnectedAsync(exception);
    }

    public static string GrupoDe(string fotografoId) => $"fotografo-{fotografoId}";
}

/// <summary>Contrato tipado do cliente; evita nomes de método em texto livre.</summary>
public interface IClienteEnsaios
{
    Task EnsaioAtualizado(EnsaioAtualizadoEvento evento);
    Task ImagemProcessada(ImagemProcessadaEvento evento);
}

public interface INotificadorEnsaios
{
    Task NotificarAtualizacaoAsync(long fotografoId, EnsaioAtualizadoEvento evento);
    Task NotificarImagemAsync(long fotografoId, ImagemProcessadaEvento evento);
}

public sealed class NotificadorEnsaios(IHubContext<EnsaiosHub, IClienteEnsaios> hub)
    : INotificadorEnsaios
{
    /// <summary>
    /// A publicação ocorre depois da persistência, nunca antes: um evento
    /// emitido para uma transação que ainda pode falhar produz uma interface
    /// que mostra algo que não aconteceu.
    /// </summary>
    public Task NotificarAtualizacaoAsync(long fotografoId, EnsaioAtualizadoEvento evento) =>
        hub.Clients
           .Group(EnsaiosHub.GrupoDe(fotografoId.ToString(System.Globalization.CultureInfo.InvariantCulture)))
           .EnsaioAtualizado(evento);

    public Task NotificarImagemAsync(long fotografoId, ImagemProcessadaEvento evento) =>
        hub.Clients
           .Group(EnsaiosHub.GrupoDe(fotografoId.ToString(System.Globalization.CultureInfo.InvariantCulture)))
           .ImagemProcessada(evento);
}
