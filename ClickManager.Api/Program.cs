using ClickManager.Api.Infra;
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
       .AdicionarDominio()
       .AdicionarProcessamento()
       .AdicionarTempoReal()
       .AdicionarVersionamento()
       .AdicionarCache();

builder.Services.AddControllers()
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

var app = builder.Build();

app.UseExceptionHandler();

// Versão inexistente no caminho (/api/v9/...) é erro do cliente: responde 400
// com a lista de versões aceitas, em vez do 404 padrão do roteamento.
app.UseMiddleware<RecusaVersaoNaoSuportada>();
app.UseHttpsRedirection();

// Imagens enviadas, servidas sem autenticação: os nomes são aleatórios
// (128 bits) e só chegam a quem recebe a listagem ou o link assinado.
var raizArmazenamento = Path.Combine(app.Environment.ContentRootPath, "armazenamento");
var tiposImagem = new FileExtensionContentTypeProvider();
tiposImagem.Mappings[".heic"] = "image/heic";

foreach (var area in new[] { Armazenamento.Galerias, Armazenamento.Portfolio })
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

app.UseAuthentication();
app.UseAuthorization();

// A ordem importa: o cache registrado antes da autorização serviria conteúdo
// de um assinante a outro, porque a chave seria calculada sem a identidade.
app.UseOutputCache();

app.MapControllers();
app.MapHub<EnsaiosHub>("/hubs/ensaios");
app.MapGet("/health", () => Results.Ok(new { status = "saudavel" }));

app.Run();

/// <summary>
/// Declaração parcial exigida pela fábrica de testes de integração, que
/// precisa de um tipo público para localizar o ponto de entrada.
/// </summary>
public partial class Program { }
