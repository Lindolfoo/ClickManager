using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClickManager.Api.Infra;

namespace ClickManager.Tests.Integration;

/// <summary>Mesmas opções de JSON da API: camelCase e enumerações como texto.</summary>
internal static class Json
{
    public static readonly JsonSerializerOptions Opcoes = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };
}

/// <summary>Guarda os e-mails em memória para que os testes leiam o link enviado.</summary>
public sealed class EmailEmMemoria : IEnviadorEmail
{
    public ConcurrentQueue<(string Para, string Assunto, string Corpo)> Enviados { get; } = new();

    public Task EnviarAsync(string para, string assunto, string corpoTexto, CancellationToken ct)
    {
        Enviados.Enqueue((para, assunto, corpoTexto));
        return Task.CompletedTask;
    }
}
