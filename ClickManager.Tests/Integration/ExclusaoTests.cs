using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClickManager.Api.Data;
using ClickManager.Contracts.Enums;
using ClickManager.Contracts.Requests;
using ClickManager.Contracts.Responses;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ClickManager.Tests.Integration;

/// <summary>Exclusão de clientes e ensaios: o que tem histórico fica.</summary>
public sealed class ExclusaoTests(FabricaDeTestes fabrica) : TestesDeApi(fabrica)
{
    [Fact]
    public async Task Cliente_sem_ensaios_e_excluido()
    {
        var conta = await NovaContaAsync();
        var cliente = await CriarClienteAsync(conta.Http);

        await ExigirAsync(HttpStatusCode.NoContent, conta.Http.DeleteAsync($"/api/clientes/{cliente.Id}"));
        Assert.Empty(await ObterAsync<List<ClienteResponse>>(conta.Http, "/api/clientes"));
        await ExigirAsync(HttpStatusCode.NotFound, conta.Http.DeleteAsync($"/api/clientes/{cliente.Id}"));
    }

    [Fact]
    public async Task Cliente_com_ensaio_so_sai_depois_do_ensaio()
    {
        var conta = await NovaContaAsync();
        var cliente = await CriarClienteAsync(conta.Http);
        var ensaio = await AgendarAsync(conta.Http, cliente.Id);

        await ExigirAsync(HttpStatusCode.Conflict, conta.Http.DeleteAsync($"/api/clientes/{cliente.Id}"));
        await ExigirAsync(HttpStatusCode.NoContent, conta.Http.DeleteAsync($"/api/ensaios/{ensaio.Id}"));
        await ExigirAsync(HttpStatusCode.NoContent, conta.Http.DeleteAsync($"/api/clientes/{cliente.Id}"));
    }

    [Fact]
    public async Task Ensaio_excluido_leva_contrato_pagamento_pendente_e_arquivos()
    {
        var conta = await NovaContaAsync();
        var ensaio = await NovoEnsaioCompletoAsync(conta.Http);
        await PagarAsync(conta.Http, ensaio.Id, StatusPagamento.Pendente);
        await ImagemNaGaleriaAsync(conta.Http, ensaio.Id);
        var pasta = Path.Combine(Fabrica.PastaArmazenamento, "galerias", $"{ensaio.Id}");
        Assert.True(Directory.Exists(pasta));

        await ExigirAsync(HttpStatusCode.NoContent, conta.Http.DeleteAsync($"/api/ensaios/{ensaio.Id}"));

        await ExigirAsync(HttpStatusCode.NotFound, conta.Http.GetAsync($"/api/v2/ensaios/{ensaio.Id}"));
        Assert.Empty(await ObterAsync<List<ContratoResponse>>(conta.Http, "/api/contratos"));
        Assert.Empty(await ObterAsync<List<PagamentoResponse>>(conta.Http, "/api/pagamentos"));
        Assert.False(Directory.Exists(pasta));
    }

    [Fact]
    public async Task Ensaio_com_contrato_assinado_nao_e_excluido()
    {
        var conta = await NovaContaAsync();
        var ensaio = await NovoEnsaioCompletoAsync(conta.Http);
        var contrato = await ContratoDoEnsaioAsync(conta.Http, ensaio.Id);
        await ExigirAsync(HttpStatusCode.NoContent, conta.Http.PatchAsync($"/api/contratos/{contrato.Id}/assinar", null));

        await ExigirAsync(HttpStatusCode.UnprocessableEntity, conta.Http.DeleteAsync($"/api/ensaios/{ensaio.Id}"));
        Assert.Equal(StatusContrato.Assinado, (await ContratoDoEnsaioAsync(conta.Http, ensaio.Id)).Status);
    }

    [Fact]
    public async Task Ensaio_com_pagamento_recebido_nao_e_excluido()
    {
        var conta = await NovaContaAsync();
        var ensaio = await NovoEnsaioCompletoAsync(conta.Http);
        await PagarAsync(conta.Http, ensaio.Id);

        await ExigirAsync(HttpStatusCode.UnprocessableEntity, conta.Http.DeleteAsync($"/api/ensaios/{ensaio.Id}"));
        Assert.Single(await ObterAsync<List<PagamentoResponse>>(conta.Http, "/api/pagamentos"));
    }

    [Fact]
    public async Task Conta_excluida_leva_ate_contrato_assinado_e_pagamento_recebido()
    {
        // LGPD: a proteção do histórico vale para o ensaio, não para a conta.
        var conta = await NovaContaAsync();
        var ensaio = await NovoEnsaioCompletoAsync(conta.Http);
        await PagarAsync(conta.Http, ensaio.Id);
        await conta.Http.PatchAsync($"/api/contratos/{(await ContratoDoEnsaioAsync(conta.Http, ensaio.Id)).Id}/assinar", null);

        await ExcluirContaAsync(conta);
        await ExigirAsync(HttpStatusCode.Unauthorized, Anonimo().PostAsJsonAsync("/api/auth/login",
            new LoginRequest { Email = conta.Email, Senha = Senha }));

        // O token ainda não venceu, mas a conta não existe mais.
        await ExigirAsync(HttpStatusCode.Unauthorized, conta.Http.GetAsync("/api/clientes"));
    }

    [Fact]
    public async Task Auditoria_perde_os_dados_da_conta_excluida_e_so_dela()
    {
        // A trilha é escrita por gatilhos, que só existem no PostgreSQL.
        if (!FabricaDeTestes.UsaPostgres) return;

        var (saiu, ficou) = (await NovaContaAsync(), await NovaContaAsync());
        var ensaio = await NovoEnsaioCompletoAsync(saiu.Http);
        await PagarAsync(saiu.Http, ensaio.Id);

        // Excluído antes da conta: também não pode sobrar na trilha.
        var avulso = await NovoEnsaioCompletoAsync(saiu.Http);
        await ExigirAsync(HttpStatusCode.NoContent, saiu.Http.DeleteAsync($"/api/ensaios/{avulso.Id}"));

        var preservado = await NovoEnsaioCompletoAsync(ficou.Http);
        await PagarAsync(ficou.Http, preservado.Id);

        var antes = await RastrosAsync(preservado.Id);
        Assert.True(await RastrosAsync(ensaio.Id) >= 3);
        Assert.True(await RastrosAsync(avulso.Id) >= 2);

        await ExcluirContaAsync(saiu);

        Assert.Equal(0, await RastrosAsync(ensaio.Id));
        Assert.Equal(0, await RastrosAsync(avulso.Id));
        Assert.Equal(antes, await RastrosAsync(preservado.Id));
        Assert.Equal(1, await ContarAsync($"""
            SELECT COUNT(*)::INT AS "Value" FROM auditoria_eventos
             WHERE tabela = 'fotografos' AND registro_id = {saiu.Id} AND operacao = 'DELETE'
               AND dados_antes IS NULL AND dados_depois IS NULL
            """));
    }

    [Fact]
    public async Task Migracao_do_expurgo_limpa_contas_antigas_e_pode_repetir()
    {
        if (!FabricaDeTestes.UsaPostgres) return;

        var ativa = await NovaContaAsync();
        var ensaio = await NovoEnsaioCompletoAsync(ativa.Http);
        var antes = await RastrosAsync(ensaio.Id);

        // Sobra de uma conta excluída quando o gatilho ainda não existia.
        const long Orfao = 900_000_001;
        await ExecutarAsync($$"""
            INSERT INTO auditoria_eventos (tabela, registro_id, operacao, dados_antes) VALUES
            ('ensaios', {{Orfao}}, 'DELETE', jsonb_build_object('fotografo_id', {{Orfao}})),
            ('contratos', 1, 'DELETE', jsonb_build_object('ensaio_id', {{Orfao}}))
            """);
        Assert.Equal(2, await RastrosAsync(Orfao));

        Fabrica.ReaplicarMigracoes();
        Fabrica.ReaplicarMigracoes();

        Assert.Equal(0, await RastrosAsync(Orfao));
        Assert.Equal(antes, await RastrosAsync(ensaio.Id));
    }

    private static async Task ExcluirContaAsync(Conta conta)
    {
        using var pedido = new HttpRequestMessage(HttpMethod.Delete, "/api/auth/me")
        {
            Content = JsonContent.Create(new ExcluirContaRequest { Senha = Senha }),
        };
        await ExigirAsync(HttpStatusCode.NoContent, conta.Http.SendAsync(pedido));
    }

    private Task<int> RastrosAsync(long ensaioId) => ContarAsync($"""
        SELECT COUNT(*)::INT AS "Value" FROM auditoria_eventos
         WHERE (tabela = 'ensaios' AND registro_id = {ensaioId})
            OR (tabela IN ('contratos', 'pagamentos')
                AND (COALESCE(dados_depois, dados_antes) ->> 'ensaio_id')::BIGINT = {ensaioId})
        """);

    private async Task<int> ContarAsync(FormattableString sql)
    {
        using var escopo = Fabrica.Services.CreateScope();
        return await escopo.ServiceProvider.GetRequiredService<AppDbContext>().Database.SqlQuery<int>(sql).SingleAsync();
    }

    private async Task ExecutarAsync(FormattableString sql)
    {
        using var escopo = Fabrica.Services.CreateScope();
        await escopo.ServiceProvider.GetRequiredService<AppDbContext>().Database.ExecuteSqlAsync(sql);
    }
}
