using System.Globalization;
using ClickManager.Api.Data;
using ClickManager.Api.Domain;
using ClickManager.Api.Infra;
using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace ClickManager.Api.Services;

public interface IContratoService
{
    Task<IReadOnlyList<ContratoResponse>> ListarAsync(long fotografoId, CancellationToken ct);
    Task<ContratoResponse> GerarAsync(long fotografoId, long ensaioId, string? conteudo, CancellationToken ct);
    Task AssinarAsync(long fotografoId, long contratoId, CancellationToken ct);

    /// <summary>Próximo número no formato CTR00001, o mesmo de fn_proximo_numero_contrato.</summary>
    Task<string> ProximoNumeroAsync(CancellationToken ct);
}

public sealed class ContratoService(AppDbContext contexto) : IContratoService
{
    private const string Prefixo = "CTR";

    public async Task<IReadOnlyList<ContratoResponse>> ListarAsync(long fotografoId, CancellationToken ct) =>
        await Consulta(fotografoId)
            .OrderByDescending(c => c.CriadoEm)
            .ToListAsync(ct);

    public async Task<ContratoResponse> GerarAsync(long fotografoId, long ensaioId, string? conteudo, CancellationToken ct)
    {
        var ensaio = await contexto.Ensaios
            .Include(e => e.Contrato)
            .FirstOrDefaultAsync(e => e.Id == ensaioId && e.FotografoId == fotografoId, ct)
            ?? throw RegraNegocioException.NaoEncontrado("Ensaio");

        if (ensaio.Status is StatusEnsaio.Cancelado)
            throw new RegraNegocioException("Não é possível gerar contrato para ensaio cancelado.");

        if (ensaio.Contrato is not null)
            throw RegraNegocioException.Conflito(
                $"Este ensaio já possui o contrato {ensaio.Contrato.Numero}.");

        contexto.Contratos.Add(new Contrato(ensaio.Id, await ProximoNumeroAsync(ct),
            string.IsNullOrWhiteSpace(conteudo) ? null : conteudo.Trim()));
        await contexto.SaveChangesAsync(ct);

        return await Consulta(fotografoId).FirstAsync(c => c.EnsaioId == ensaioId, ct);
    }

    public async Task AssinarAsync(long fotografoId, long contratoId, CancellationToken ct)
    {
        var ensaio = await contexto.Ensaios
            .Include(e => e.Contrato)
            .FirstOrDefaultAsync(e => e.FotografoId == fotografoId
                                   && e.Contrato != null && e.Contrato.Id == contratoId, ct)
            ?? throw RegraNegocioException.NaoEncontrado("Contrato");

        ensaio.Contrato!.Assinar();
        await contexto.SaveChangesAsync(ct);
    }

    public async Task<string> ProximoNumeroAsync(CancellationToken ct)
    {
        // Numeração global (a restrição de unicidade do banco é global).
        var numeros = await contexto.Contratos.AsNoTracking()
            .Where(c => c.Numero.StartsWith(Prefixo))
            .Select(c => c.Numero)
            .ToListAsync(ct);

        var maior = numeros
            .Select(n => long.TryParse(n.AsSpan(Prefixo.Length), NumberStyles.None,
                                       CultureInfo.InvariantCulture, out var v) ? v : 0)
            .DefaultIfEmpty(0)
            .Max();

        return Prefixo + (maior + 1).ToString("D5", CultureInfo.InvariantCulture);
    }

    private IQueryable<ContratoResponse> Consulta(long fotografoId) =>
        contexto.Ensaios.AsNoTracking()
            .Where(e => e.FotografoId == fotografoId && e.Contrato != null)
            .Select(e => new ContratoResponse
            {
                Id = e.Contrato!.Id,
                EnsaioId = e.Id,
                Numero = e.Contrato.Numero,
                Status = e.Contrato.Status,
                DataAssinatura = e.Contrato.DataAssinatura,
                CriadoEm = e.Contrato.CriadoEm,
                EnsaioTitulo = e.Titulo,
                ClienteNome = e.Cliente.Nome,
                Valor = e.Valor,
            });
}
