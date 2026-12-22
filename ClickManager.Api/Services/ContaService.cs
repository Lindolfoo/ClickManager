using System.Security.Cryptography;
using System.Text;
using ClickManager.Api.Auth;
using ClickManager.Api.Data;
using ClickManager.Api.Domain;
using ClickManager.Api.Infra;
using ClickManager.Contracts.Requests;
using Microsoft.EntityFrameworkCore;

namespace ClickManager.Api.Services;

/// <summary>Ciclo de vida da conta do fotógrafo, fora o login.</summary>
public interface IContaService
{
    Task<Fotografo> ObterAsync(long fotografoId, CancellationToken ct);
    Task<Fotografo> RegistrarAsync(RegistrarFotografoRequest requisicao, CancellationToken ct);
    Task SolicitarRedefinicaoAsync(string emailInformado, CancellationToken ct);
    Task RedefinirSenhaAsync(string token, string novaSenha, CancellationToken ct);
    Task ExcluirAsync(long fotografoId, string senha, CancellationToken ct);
    Task<Fotografo> DefinirFotoAsync(long fotografoId, Stream conteudo, string extensao, CancellationToken ct);
    Task<Fotografo> RemoverFotoAsync(long fotografoId, CancellationToken ct);
    Task<Fotografo> EscolherBannerAsync(long fotografoId, string preset, CancellationToken ct);
    Task<Fotografo> DefinirBannerImagemAsync(long fotografoId, Stream conteudo, string extensao, CancellationToken ct);
}

public sealed class ContaService(
    AppDbContext contexto,
    IArmazenamento armazenamento,
    IEnviadorEmail email,
    OpcoesApp app,
    TimeProvider relogio) : IContaService
{
    private static readonly TimeSpan ValidadeRedefinicao = TimeSpan.FromHours(1);

    public async Task<Fotografo> ObterAsync(long fotografoId, CancellationToken ct) =>
        await contexto.Fotografos.FirstOrDefaultAsync(f => f.Id == fotografoId, ct)
        ?? throw RegraNegocioException.NaoEncontrado("Fotógrafo");

    public async Task<Fotografo> RegistrarAsync(RegistrarFotografoRequest requisicao, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(requisicao);

        var emailNormalizado = requisicao.Email.Trim().ToLowerInvariant();

        // E-mail é único (restrição uq_fotografos_email). A mensagem diz que já
        // existe conta: na tela de cadastro isso é o esperado, e a recuperação
        // de senha continua sem revelar cadastros.
#pragma warning disable CA1304, CA1311, CA1862 // traduzido para lower() no SQL
        if (await contexto.Fotografos.AnyAsync(f => f.Email.ToLower() == emailNormalizado, ct))
#pragma warning restore CA1304, CA1311, CA1862
            throw RegraNegocioException.Conflito("Já existe uma conta com este e-mail. Use \"Esqueci minha senha\" para recuperá-la.");

        var fotografo = new Fotografo(
            requisicao.Nome.Trim(), emailNormalizado,
            BCrypt.Net.BCrypt.HashPassword(requisicao.Senha, workFactor: 11),
            requisicao.PlanoAtivo,
            telefone: string.IsNullOrWhiteSpace(requisicao.Telefone) ? null : requisicao.Telefone.Trim());

        contexto.Fotografos.Add(fotografo);
        await contexto.SaveChangesAsync(ct);
        return fotografo;
    }

    /// <summary>
    /// Sempre termina sem erro, exista ou não o e-mail: a resposta não pode
    /// servir para descobrir quem tem conta. O token vai só no e-mail; o banco
    /// guarda o resumo SHA-256 (coluna token_reset_hash).
    /// </summary>
    public async Task SolicitarRedefinicaoAsync(string emailInformado, CancellationToken ct)
    {
        var normalizado = (emailInformado ?? string.Empty).Trim().ToLowerInvariant();

#pragma warning disable CA1304, CA1311, CA1862 // traduzido para lower() no SQL
        var fotografo = await contexto.Fotografos.FirstOrDefaultAsync(f => f.Email.ToLower() == normalizado, ct);
#pragma warning restore CA1304, CA1311, CA1862
        if (fotografo is null)
            return;

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

        fotografo.RegistrarPedidoRedefinicao(Resumo(token), relogio.GetUtcNow().Add(ValidadeRedefinicao));
        await contexto.SaveChangesAsync(ct);

        var link = $"{app.UrlPainel.TrimEnd('/')}/redefinir-senha.html?token={Uri.EscapeDataString(token)}";

        await email.EnviarAsync(fotografo.Email, "Redefinição de senha — Click Manager",
            $"""
            Olá, {fotografo.Nome}.

            Recebemos um pedido para redefinir a senha da sua conta no Click Manager.
            Para escolher uma nova senha, abra o link abaixo (válido por 1 hora):

            {link}

            Se não foi você, ignore esta mensagem: sua senha atual continua valendo.
            """, ct);
    }

    public async Task RedefinirSenhaAsync(string token, string novaSenha, CancellationToken ct)
    {
        var resumo = Resumo(token ?? string.Empty);
        var agora = relogio.GetUtcNow();

        var fotografo = await contexto.Fotografos.FirstOrDefaultAsync(f => f.TokenResetHash == resumo, ct);

        if (fotografo is null || fotografo.TokenResetExpiraEm is null || fotografo.TokenResetExpiraEm < agora)
            throw new RegraNegocioException(
                "Link inválido ou expirado. Solicite um novo em \"Esqueci minha senha\".",
                StatusCodes.Status400BadRequest);

        // TrocarSenha também apaga o token: o link vale uma única vez.
        fotografo.TrocarSenha(BCrypt.Net.BCrypt.HashPassword(novaSenha, workFactor: 11));
        await contexto.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Exclusão definitiva (LGPD). A ordem respeita as chaves estrangeiras:
    /// ensaios referenciam clientes com RESTRICT, então saem primeiro.
    /// </summary>
    public async Task ExcluirAsync(long fotografoId, string senha, CancellationToken ct)
    {
        var fotografo = await ObterAsync(fotografoId, ct);

        if (!Senhas.Confere(senha, fotografo.SenhaHash))
            throw new RegraNegocioException("Senha incorreta.");

        var ensaios = await contexto.Ensaios
            .Where(e => e.FotografoId == fotografoId)
            .Select(e => e.Id)
            .ToListAsync(ct);

        await using (var transacao = await contexto.Database.BeginTransactionAsync(ct))
        {
            await contexto.Pagamentos.Where(p => ensaios.Contains(p.EnsaioId)).ExecuteDeleteAsync(ct);
            await contexto.Contratos.Where(c => ensaios.Contains(c.EnsaioId)).ExecuteDeleteAsync(ct);
            await contexto.ImagensGaleria.Where(i => ensaios.Contains(i.EnsaioId)).ExecuteDeleteAsync(ct);
            await contexto.Ensaios.Where(e => e.FotografoId == fotografoId).ExecuteDeleteAsync(ct);
            await contexto.Clientes.Where(c => c.FotografoId == fotografoId).ExecuteDeleteAsync(ct);
            await contexto.Disponibilidades.Where(d => d.FotografoId == fotografoId).ExecuteDeleteAsync(ct);
            await contexto.ImagensPortfolio.Where(i => i.FotografoId == fotografoId).ExecuteDeleteAsync(ct);
            await contexto.Fotografos.Where(f => f.Id == fotografoId).ExecuteDeleteAsync(ct);
            await transacao.CommitAsync(ct);
        }

        // Arquivos depois do banco: se a remoção em disco falhar, nenhum dado
        // pessoal fica acessível, porque as URLs deixam de ser listadas.
        foreach (var ensaioId in ensaios)
            armazenamento.RemoverPasta(Armazenamento.Galerias, ensaioId);
        armazenamento.RemoverPasta(Armazenamento.Portfolio, fotografoId);
        armazenamento.RemoverPasta(Armazenamento.Perfil, fotografoId);
    }

    public async Task<Fotografo> DefinirFotoAsync(
        long fotografoId, Stream conteudo, string extensao, CancellationToken ct)
    {
        var fotografo = await ObterAsync(fotografoId, ct);
        var anterior = fotografo.FotoUrl;

        var (nome, _) = await armazenamento.GravarAsync(Armazenamento.Perfil, fotografoId, conteudo, extensao, ct);
        fotografo.DefinirFoto(IArmazenamento.Url(Armazenamento.Perfil, fotografoId, nome));
        await contexto.SaveChangesAsync(ct);

        RemoverArquivoAnterior(fotografoId, anterior);
        return fotografo;
    }

    public async Task<Fotografo> RemoverFotoAsync(long fotografoId, CancellationToken ct)
    {
        var fotografo = await ObterAsync(fotografoId, ct);
        var anterior = fotografo.FotoUrl;

        fotografo.DefinirFoto(null);
        await contexto.SaveChangesAsync(ct);

        RemoverArquivoAnterior(fotografoId, anterior);
        return fotografo;
    }

    public async Task<Fotografo> EscolherBannerAsync(long fotografoId, string preset, CancellationToken ct)
    {
        var fotografo = await ObterAsync(fotografoId, ct);
        var anterior = fotografo.BannerUrl;

        fotografo.EscolherBannerPreset(preset);
        await contexto.SaveChangesAsync(ct);

        RemoverArquivoAnterior(fotografoId, anterior);
        return fotografo;
    }

    public async Task<Fotografo> DefinirBannerImagemAsync(
        long fotografoId, Stream conteudo, string extensao, CancellationToken ct)
    {
        var fotografo = await ObterAsync(fotografoId, ct);
        var anterior = fotografo.BannerUrl;

        var (nome, _) = await armazenamento.GravarAsync(Armazenamento.Perfil, fotografoId, conteudo, extensao, ct);
        fotografo.DefinirBannerImagem(IArmazenamento.Url(Armazenamento.Perfil, fotografoId, nome));
        await contexto.SaveChangesAsync(ct);

        RemoverArquivoAnterior(fotografoId, anterior);
        return fotografo;
    }

    private void RemoverArquivoAnterior(long fotografoId, string? url)
    {
        if (!string.IsNullOrEmpty(url))
            armazenamento.Remover(Armazenamento.Perfil, fotografoId, Path.GetFileName(url));
    }

    private static string Resumo(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
}
