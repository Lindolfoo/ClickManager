using System.Security.Cryptography;

namespace ClickManager.Api.Processing;

/// <summary>
/// Copia o arquivo recebido para o destino e calcula o seu resumo
/// criptográfico na mesma passagem, em blocos sucessivos.
/// </summary>
/// <remarks>
/// A leitura integral manteria o arquivo inteiro em memória durante todo o
/// processamento. Em blocos, a memória retida é a de um único bloco, qualquer
/// que seja o tamanho da imagem.
/// </remarks>
public static class ResumoDeArquivo
{
    private const int TamanhoBloco = 81_920;

    public static async Task<byte[]> CopiarECalcularAsync(
        Stream origem, Stream destino, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(origem);
        ArgumentNullException.ThrowIfNull(destino);

        using var resumo = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        // O bloco atravessa a espera; a visão existe só no trecho síncrono.
        Memory<byte> bloco = new byte[TamanhoBloco];
        int lidos;

        while ((lidos = await origem.ReadAsync(bloco, token)) > 0)
        {
            // Fatia sem cópia: nenhum vetor novo por iteração. A visão é
            // declarada e consumida antes da próxima espera, condição que a
            // linguagem exige para admiti-la em método assíncrono.
            ReadOnlySpan<byte> uteis = bloco.Span[..lidos];
            resumo.AppendData(uteis);
            await destino.WriteAsync(bloco[..lidos], token);
        }

        // Só a extensão efetivamente preenchida é considerada.
        byte[] digest = resumo.GetCurrentHash();
        return digest;
    }
}
