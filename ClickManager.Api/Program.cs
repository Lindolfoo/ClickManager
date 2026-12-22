using System.Text.Json.Serialization;
using ClickManager.Api.Infra;
using ClickManager.Api.Data;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using ClickManager.Api.Composition;
using ClickManager.Api.Hubs;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseDefaultServiceProvider((contexto, opcoes) =>
{
    // Constrói o grafo inteiro na subida: dependência não registrada
    // derruba a aplicação aqui, e não na primeira requisição afetada.
    opcoes.ValidateOnBuild = true;

    // Reprova componente de vida longa que receba outro por requisição,
    // que é precisamente a dependência cativa descrita acima.
    opcoes.ValidateScopes = true;
});

// Raiz de composição: cada módulo registra as próprias dependências.
builder.Services
       .AdicionarDados(builder.Configuration)
       .AdicionarAutenticacao(builder.Configuration)
       .AdicionarOpcoes(builder.Configuration)
       .AdicionarLimitesDeTaxa(builder.Configuration)
       .AdicionarDominio()
       .AdicionarProcessamento()
       .AdicionarTempoReal()
       .AdicionarVersionamento()
       .AdicionarCache();

// O painel web roda em outra origem (outro domínio ou porta) e precisa de
// permissão explícita do navegador para chamar a API.
var origensPainel = builder.Configuration.GetSection("Cors:OrigensPermitidas").Get<string[]>() ?? [];
builder.Services.AddCors(opcoes => opcoes.AddDefaultPolicy(politica =>
    politica.WithOrigins(origensPainel)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .WithExposedHeaders("api-supported-versions", "Retry-After")));

builder.Services.AddControllers()
       .AddJsonOptions(opcoes =>
       {
           // Enumerações como texto ("Pago", "Agendado"): legível no painel e
           // no log. Números continuam aceitos na entrada.
           opcoes.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
       })
       .ConfigureApiBehaviorOptions(opcoes =>
       {
           // Validação recusada: a primeira mensagem vai em "detail", que é o
           // campo exibido pelo aplicativo ao fotógrafo.
           opcoes.InvalidModelStateResponseFactory = contexto =>
           {
               var primeira = contexto.ModelState.Values
                   .SelectMany(v => v.Errors)
                   .Select(e => e.ErrorMessage)
                   .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m));

               return new BadRequestObjectResult(new ValidationProblemDetails(contexto.ModelState)
               {
                   Title = "Dados inválidos.",
                   Detail = primeira ?? "Verifique os dados informados.",
                   Status = StatusCodes.Status400BadRequest,
               });
           };
       });
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<TratadorExcecoes>();
builder.Services.AddAuthorization();

// Atrás de proxy (nginx ou PaaS) a conexão chega do proxy: sem isto o limite
// de tentativas por endereço seria um só, compartilhado por todos os usuários.
builder.Services.Configure<ForwardedHeadersOptions>(opcoes =>
{
    opcoes.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

    // Em PaaS o endereço do proxy varia, então o cabeçalho é aceito de qualquer
    // origem. A API não deve ficar exposta diretamente à internet; com proxy de
    // endereço fixo, restrinja por KnownProxies.
    opcoes.KnownIPNetworks.Clear();
    opcoes.KnownProxies.Clear();
});

var app = builder.Build();

// Primeiro do pipeline: o restante precisa enxergar o endereço real do cliente.
app.UseForwardedHeaders();
app.UseExceptionHandler();

app.Use((contexto, proximo) =>
{
    // OnStarting, e não atribuição direta: o tratador de exceções limpa os
    // cabeçalhos, e a resposta de erro também precisa sair protegida.
    contexto.Response.OnStarting(() =>
    {
        var cabecalhos = contexto.Response.Headers;
        cabecalhos.XContentTypeOptions = "nosniff";
        cabecalhos.XFrameOptions = "DENY";
        cabecalhos["Referrer-Policy"] = "no-referrer";
        cabecalhos.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
        cabecalhos["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        return Task.CompletedTask;
    });
    return proximo(contexto);
});

// Versão inexistente no caminho (/api/v9/...) é erro do cliente: responde 400
// com a lista de versões aceitas, em vez do 404 padrão do roteamento.
app.UseMiddleware<RecusaVersaoNaoSuportada>();
app.UseHttpsRedirection();

// Imagens enviadas, servidas sem autenticação: os nomes são aleatórios
// (128 bits) e só chegam a quem recebe a listagem ou o link assinado.
var raizArmazenamento = Path.Combine(app.Environment.ContentRootPath, "armazenamento");
var tiposImagem = new FileExtensionContentTypeProvider();
tiposImagem.Mappings[".heic"] = "image/heic";

foreach (var area in Armazenamento.Areas)
{
    var pasta = Path.Combine(raizArmazenamento, area);
    Directory.CreateDirectory(pasta);
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(pasta),
        RequestPath = "/" + area,
        ContentTypeProvider = tiposImagem,
    });
}

app.UseCors();
app.UseRateLimiter();

app.UseAuthentication();
app.UseAuthorization();

// A ordem importa: o cache registrado antes da autorização serviria conteúdo
// de um assinante a outro, porque a chave seria calculada sem a identidade.
app.UseOutputCache();

app.MapControllers();
app.MapHub<EnsaiosHub>("/hubs/ensaios");

// Consulta o banco: processo no ar sem banco não atende ninguém.
app.MapGet("/health", async (AppDbContext contexto, CancellationToken ct) =>
    await contexto.Database.CanConnectAsync(ct)
        ? Results.Ok(new { status = "saudavel" })
        : Results.Json(new { status = "indisponivel" }, statusCode: StatusCodes.Status503ServiceUnavailable));

app.Run();

/// <summary>
/// Declaração parcial exigida pela fábrica de testes de integração, que
/// precisa de um tipo público para localizar o ponto de entrada.
/// </summary>
public partial class Program { }
