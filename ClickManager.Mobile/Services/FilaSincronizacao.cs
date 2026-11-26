using System.Net.Http.Json;
using System.Text.Json;
using ClickManager.Mobile.Storage;

namespace ClickManager.Mobile.Services;

/// <summary>Reprocessa as operações registradas enquanto o aparelho esteve sem rede.</summary>
public interface IFilaSincronizacao
{
    Task EnfileirarAsync<T>(string recurso, T corpo, Guid chaveIdempotencia);
    Task<int> ProcessarPendentesAsync();
    Task<int> ContarPendentesAsync();
}

public sealed class FilaSincronizacao : IFilaSincronizacao, IDisposable
{
    private readonly IBancoLocal _banco;
    private readonly IApiClient _api;
    private readonly IConectividade _conectividade;
    private readonly SemaphoreSlim _trava = new(1, 1);

    private static readonly JsonSerializerOptions Json =
        new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public FilaSincronizacao(IBancoLocal banco, IApiClient api, IConectividade conectividade)
    {
        _banco = banco;
        _api = api;
        _conectividade = conectividade;
    }

    public void Dispose() => _trava.Dispose();

    public Task EnfileirarAsync<T>(string recurso, T corpo, Guid chaveIdempotencia) =>
        _banco.EnfileirarAsync(new OperacaoPendente
        {
            Recurso = recurso,
            Metodo = "POST",
            CorpoJson = JsonSerializer.Serialize(corpo, Json),
            ChaveIdempotencia = chaveIdempotencia.ToString(),
            CriadaEm = DateTime.UtcNow
        });

    public async Task<int> ProcessarPendentesAsync()
    {
        if (!_conectividade.TemConexao) return 0;

        // Impede que o retorno do aplicativo ao primeiro plano dispare duas
        // execuções simultâneas sobre a mesma fila.
        if (!await _trava.WaitAsync(0)) return 0;

        try
        {
            var pendentes = await _banco.ObterPendentesAsync();
            var enviadas = 0;

            foreach (var op in pendentes)
            {
                var corpo = JsonDocument.Parse(op.CorpoJson).RootElement;

                var resultado = await _api.EnviarAsync<JsonElement, object>(op.Recurso, corpo);

                if (resultado.Sucesso)
                {
                    await _banco.RemoverPendenteAsync(op.Id);
                    enviadas++;
                }
                else if (resultado.SemConexao)
                {
                    // A rede caiu no meio do processamento: interrompe e tenta depois.
                    break;
                }
                else
                {
                    // Erro de regra de negócio: registra e segue para a próxima,
                    // evitando que um item inválido trave a fila inteira.
                    await _banco.RegistrarFalhaAsync(op.Id, resultado.Erro ?? "desconhecido");
                }
            }

            return enviadas;
        }
        finally
        {
            _trava.Release();
        }
    }

    public async Task<int> ContarPendentesAsync() =>
        (await _banco.ObterPendentesAsync()).Count;
}
