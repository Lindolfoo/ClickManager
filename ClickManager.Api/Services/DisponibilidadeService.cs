using ClickManager.Api.Data;
using ClickManager.Api.Domain;
using ClickManager.Api.Infra;
using ClickManager.Contracts.Responses;
using Microsoft.EntityFrameworkCore;

namespace ClickManager.Api.Services;

public interface IDisponibilidadeService
{
    Task<DisponibilidadeResponse> ObterAsync(long fotografoId, CancellationToken ct);

    /// <summary>Substitui a grade semanal inteira pela informada.</summary>
    Task<DisponibilidadeResponse> SubstituirAsync(
        long fotografoId, IReadOnlyList<FaixaDisponibilidade> faixas, CancellationToken ct);
}

public sealed class DisponibilidadeService(AppDbContext contexto) : IDisponibilidadeService
{
    public async Task<DisponibilidadeResponse> ObterAsync(long fotografoId, CancellationToken ct)
    {
        var faixas = await contexto.Disponibilidades.AsNoTracking()
            .Where(d => d.FotografoId == fotografoId)
            .Select(d => new FaixaDisponibilidade
            {
                Dia = d.DiaSemana,
                Inicio = d.HoraInicio,
                Fim = d.HoraFim,
                Ativo = d.Ativo,
            })
            .ToListAsync(ct);

        return new DisponibilidadeResponse
        {
            Faixas = faixas.OrderBy(f => f.Dia).ThenBy(f => f.Inicio).ToList(),
        };
    }

    public async Task<DisponibilidadeResponse> SubstituirAsync(
        long fotografoId, IReadOnlyList<FaixaDisponibilidade> faixas, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(faixas);

        foreach (var faixa in faixas.Where(f => f.Fim <= f.Inicio))
            throw new RegraNegocioException(
                $"Na faixa de {Dia(faixa.Dia)}, o fim deve ser posterior ao início.", StatusCodes.Status400BadRequest);

        // Mesma regra do gatilho tg_disponibilidades_validacao: no mesmo dia,
        // as faixas não podem se sobrepor.
        foreach (var dia in faixas.GroupBy(f => f.Dia))
        {
            var ordenadas = dia.OrderBy(f => f.Inicio).ToList();
            for (var i = 1; i < ordenadas.Count; i++)
            {
                if (ordenadas[i].Inicio < ordenadas[i - 1].Fim)
                    throw RegraNegocioException.Conflito(
                        $"Há faixas sobrepostas em {Dia(dia.Key)}.");
            }
        }

        // Remoção antes da inclusão, em passos separados: o gatilho do banco
        // compararia as novas faixas com as antigas ainda presentes.
        await using var transacao = await contexto.Database.BeginTransactionAsync(ct);

        await contexto.Disponibilidades
            .Where(d => d.FotografoId == fotografoId)
            .ExecuteDeleteAsync(ct);

        contexto.Disponibilidades.AddRange(faixas.Select(f =>
            new Disponibilidade(fotografoId, f.Dia, f.Inicio, f.Fim, f.Ativo)));

        await contexto.SaveChangesAsync(ct);
        await transacao.CommitAsync(ct);

        return await ObterAsync(fotografoId, ct);
    }

    private static string Dia(DayOfWeek dia) => dia switch
    {
        DayOfWeek.Sunday => "domingo",
        DayOfWeek.Monday => "segunda-feira",
        DayOfWeek.Tuesday => "terça-feira",
        DayOfWeek.Wednesday => "quarta-feira",
        DayOfWeek.Thursday => "quinta-feira",
        DayOfWeek.Friday => "sexta-feira",
        _ => "sábado",
    };
}
