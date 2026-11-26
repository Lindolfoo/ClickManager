using SQLite;

namespace ClickManager.Mobile.Storage;

public interface IBancoLocal
{
    Task<List<EnsaioLocal>> ObterEnsaiosAsync();
    Task SalvarEnsaiosAsync(IEnumerable<EnsaioLocal> ensaios);
    Task<List<ClienteLocal>> ObterClientesAsync();
    Task SalvarClientesAsync(IEnumerable<ClienteLocal> clientes);
    Task EnfileirarAsync(OperacaoPendente operacao);
    Task<List<OperacaoPendente>> ObterPendentesAsync();
    Task RemoverPendenteAsync(int id);
    Task RegistrarFalhaAsync(int id, string erro);
    Task LimparTudoAsync();
}

public sealed class BancoLocal : IBancoLocal
{
    private readonly SQLiteAsyncConnection _conexao;

    public BancoLocal()
    {
        var caminho = Path.Combine(FileSystem.AppDataDirectory, "clickmanager.db3");
        _conexao = new SQLiteAsyncConnection(caminho,
            SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);

        _conexao.CreateTableAsync<EnsaioLocal>().Wait();
        _conexao.CreateTableAsync<ClienteLocal>().Wait();
        _conexao.CreateTableAsync<OperacaoPendente>().Wait();
    }

    // A agenda local guarda apenas a janela útil de trabalho em campo.
    // O limite é calculado antes da consulta: o sqlite-net não traduz
    // chamadas de método como AddDays para SQL.
    public Task<List<EnsaioLocal>> ObterEnsaiosAsync()
    {
        var limite = DateTime.Now.AddDays(-7);

        return _conexao.Table<EnsaioLocal>()
                       .Where(e => e.DataHora >= limite)
                       .OrderBy(e => e.DataHora)
                       .ToListAsync();
    }

    public async Task SalvarEnsaiosAsync(IEnumerable<EnsaioLocal> ensaios)
    {
        foreach (var e in ensaios)
        {
            var local = await _conexao.FindAsync<EnsaioLocal>(e.Id);

            // Última escrita vence: só sobrescreve se o servidor for mais recente.
            if (local is null || e.AtualizadoEm > local.AtualizadoEm)
                await _conexao.InsertOrReplaceAsync(e);
        }
    }

    public Task<List<ClienteLocal>> ObterClientesAsync() =>
        _conexao.Table<ClienteLocal>().OrderBy(c => c.Nome).ToListAsync();

    public async Task SalvarClientesAsync(IEnumerable<ClienteLocal> clientes)
    {
        foreach (var c in clientes)
        {
            var local = await _conexao.FindAsync<ClienteLocal>(c.Id);
            if (local is null || c.AtualizadoEm > local.AtualizadoEm)
                await _conexao.InsertOrReplaceAsync(c);
        }
    }

    public Task EnfileirarAsync(OperacaoPendente operacao) =>
        _conexao.InsertAsync(operacao);

    public Task<List<OperacaoPendente>> ObterPendentesAsync() =>
        _conexao.Table<OperacaoPendente>()
                .Where(o => o.Tentativas < 5)
                .OrderBy(o => o.CriadaEm)
                .ToListAsync();

    public Task RemoverPendenteAsync(int id) =>
        _conexao.DeleteAsync<OperacaoPendente>(id);

    public async Task RegistrarFalhaAsync(int id, string erro)
    {
        var op = await _conexao.FindAsync<OperacaoPendente>(id);
        if (op is null) return;

        op.Tentativas++;
        op.UltimoErro = erro;
        await _conexao.UpdateAsync(op);
    }

    public async Task LimparTudoAsync()
    {
        await _conexao.DeleteAllAsync<EnsaioLocal>();
        await _conexao.DeleteAllAsync<ClienteLocal>();
        await _conexao.DeleteAllAsync<OperacaoPendente>();
    }
}
