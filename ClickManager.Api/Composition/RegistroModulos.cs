using Asp.Versioning;
using ClickManager.Api.Auth;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using ClickManager.Api.Data;
using ClickManager.Api.Hubs;
using ClickManager.Api.Infra;
using ClickManager.Api.Processing;
using ClickManager.Api.Services;
using ClickManager.Contracts.Enums;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.EntityFrameworkCore;

namespace ClickManager.Api.Composition;

/// <summary>
/// Raiz de composição da aplicação, organizada em extensões por módulo.
/// </summary>
/// <remarks>
/// Concentrar o registro em um único ponto permite ler, em uma tela, todo o
/// grafo de dependências da aplicação. A alternativa — cada classe resolvendo
/// o que precisa a partir do provedor — reintroduz o acoplamento que a
/// inversão de controle existe para evitar, com o agravante de que a falha
/// passa a ocorrer em tempo de execução, não de inicialização.
/// </remarks>
public static class RegistroModulos
{
    /// <summary>
    /// Módulo de acesso a dados.
    /// </summary>
    /// <remarks>
    /// O contexto é registrado como <c>Scoped</c>: ele mantém o rastreamento
    /// de mudanças e não é seguro para uso concorrente, de modo que cada
    /// requisição precisa da sua própria instância.
    /// </remarks>
    public static IServiceCollection AdicionarDados(
        this IServiceCollection servicos, IConfiguration configuracao)
    {
        servicos.AddDbContext<AppDbContext>(opcoes =>
            opcoes.UseNpgsql(configuracao.GetConnectionString("Principal"), npgsql =>
            {
                // Tipos enumerados nativos do PostgreSQL. A correspondência
                // com as enumerações do domínio preserva no banco a restrição
                // de domínio: um valor fora do conjunto é recusado pelo
                // servidor, mesmo que a escrita venha por fora da aplicação.
                // Os rótulos seguem a forma do script do banco.
                npgsql.MapEnum<StatusEnsaio>("status_ensaio");
                npgsql.MapEnum<StatusContrato>("status_contrato");
                npgsql.MapEnum<StatusPagamento>("status_pagamento");
                npgsql.MapEnum<MetodoPagamento>("metodo_pagamento");
                npgsql.MapEnum<StatusCliente>("status_cliente");
                npgsql.MapEnum<PlanoAssinatura>("plano_assinatura");
            }));

        return servicos;
    }

    /// <summary>
    /// Módulo de autenticação por token JWT.
    /// </summary>
    /// <remarks>
    /// A chave vem da configuração (<c>Jwt:Chave</c>). Em produção ela deve vir
    /// de variável de ambiente ou cofre de segredos, nunca do repositório.
    /// </remarks>
    /// <summary>Opções tipadas das seções App e Email.</summary>
    public static IServiceCollection AdicionarOpcoes(
        this IServiceCollection servicos, IConfiguration configuracao)
    {
        servicos.AddSingleton(configuracao.GetSection(OpcoesApp.Secao).Get<OpcoesApp>() ?? new OpcoesApp());
        servicos.AddSingleton(configuracao.GetSection(OpcoesEmail.Secao).Get<OpcoesEmail>() ?? new OpcoesEmail());
        return servicos;
    }

    public static IServiceCollection AdicionarAutenticacao(
        this IServiceCollection servicos, IConfiguration configuracao)
    {
        var opcoes = configuracao.GetSection(OpcoesJwt.Secao).Get<OpcoesJwt>() ?? new OpcoesJwt();
        var chave = opcoes.ObterChave();

        servicos.AddSingleton(opcoes);
        servicos.AddSingleton(TimeProvider.System);
        servicos.AddSingleton<IEmissorToken, EmissorToken>();

        servicos.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(jwt =>
                {
                    jwt.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidIssuer = opcoes.Emissor,
                        ValidateAudience = true,
                        ValidAudience = opcoes.Audiencia,
                        ValidateIssuerSigningKey = true,
                        IssuerSigningKey = chave,
                        ValidateLifetime = true,
                        ClockSkew = TimeSpan.FromMinutes(1),
                    };

                    // O SignalR não envia cabeçalho em WebSocket: o token
                    // chega pela cadeia de consulta, aceita só no hub.
                    jwt.Events = new JwtBearerEvents
                    {
                        OnTokenValidated = CarimboSessao.ValidarAsync,
                        OnMessageReceived = contexto =>
                        {
                            var token = contexto.Request.Query["access_token"];
                            if (!string.IsNullOrEmpty(token) &&
                                contexto.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                                contexto.Token = token;

                            return Task.CompletedTask;
                        },
                    };
                });

        return servicos;
    }

    /// <summary>
    /// Módulo de regras de negócio.
    /// </summary>
    /// <remarks>
    /// Os serviços de domínio são <c>Scoped</c> porque dependem do contexto de
    /// dados. Registrá-los como <c>Singleton</c> produziria uma dependência
    /// cativa: o contexto, que deveria viver por requisição, ficaria preso à
    /// instância única do serviço e seria compartilhado entre requisições
    /// simultâneas — defeito que só se manifesta sob concorrência e costuma
    /// aparecer primeiro em produção.
    /// </remarks>
    public static IServiceCollection AdicionarDominio(this IServiceCollection servicos)
    {
        servicos.AddScoped<IEnsaioService, EnsaioService>();
        servicos.AddScoped<IAgendamentoService, AgendamentoService>();
        servicos.AddScoped<IClienteService, ClienteService>();
        servicos.AddScoped<IPagamentoService, PagamentoService>();
        servicos.AddScoped<IContratoService, ContratoService>();
        servicos.AddScoped<IPerfilService, PerfilService>();
        servicos.AddScoped<IDisponibilidadeService, DisponibilidadeService>();
        servicos.AddScoped<IPortfolioService, PortfolioService>();
        servicos.AddScoped<IGaleriaService, GaleriaService>();

        servicos.AddScoped<IContaService, ContaService>();
        servicos.AddScoped<IContatoService, ContatoService>();
        servicos.AddSingleton<IEnviadorEmail, EnviadorEmail>();

        // Sem estado e seguro para uso concorrente: grava em disco por caminho.
        servicos.AddSingleton<IArmazenamento, Armazenamento>();
        servicos.AddScoped<IProcessamentoImagem, ProcessamentoImagem>();

        return servicos;
    }

    /// <summary>
    /// Módulo de processamento assíncrono.
    /// </summary>
    /// <remarks>
    /// A fila é <c>Singleton</c> por natureza: ela representa um recurso único
    /// e compartilhado da aplicação, cujo estado precisa sobreviver às
    /// requisições. O consumidor, por sua vez, cria um escopo por item para
    /// obter as dependências <c>Scoped</c> de que necessita.
    /// </remarks>
    public static IServiceCollection AdicionarProcessamento(
        this IServiceCollection servicos)
    {
        servicos.AddSingleton<IFilaImagens>(_ => new FilaImagens(capacidade: 500));
        servicos.AddHostedService<ProcessadorImagens>();

        return servicos;
    }

    /// <summary>
    /// Módulo de notificação em tempo real.
    /// </summary>
    public static IServiceCollection AdicionarTempoReal(this IServiceCollection servicos)
    {
        servicos.AddSignalR();

        // O notificador depende apenas de IHubContext, que é Singleton seguro
        // para uso concorrente; por isso ele também pode ser Singleton.
        servicos.AddSingleton<INotificadorEnsaios, NotificadorEnsaios>();

        return servicos;
    }

    /// <summary>
    /// Módulo de versionamento da interface de programação.
    /// </summary>
    /// <remarks>
    /// A versão é lida do caminho da requisição, e não de cabeçalho, para que
    /// a diferença entre as versões fique visível no próprio endereço e em
    /// qualquer registro de acesso. A versão padrão é assumida quando o
    /// cliente não a informa, preservando os consumidores anteriores à adoção
    /// da política.
    /// </remarks>
    public static IServiceCollection AdicionarVersionamento(
        this IServiceCollection servicos)
    {
        servicos.AddApiVersioning(opcoes =>
                {
                    opcoes.DefaultApiVersion = new ApiVersion(1, 0);
                    opcoes.AssumeDefaultVersionWhenUnspecified = true;
                    opcoes.ReportApiVersions = true;
                    opcoes.ApiVersionReader = new UrlSegmentApiVersionReader();
                })
                .AddApiExplorer(opcoes =>
                {
                    opcoes.GroupNameFormat = "'v'VVV";
                    opcoes.SubstituteApiVersionInUrl = true;
                });

        return servicos;
    }

    /// <summary>
    /// Módulo de cache de resposta.
    /// </summary>
    /// <remarks>
    /// A política varia por assinante. Sem essa variação, o cache serviria a
    /// agenda de um fotógrafo para outro — uma falha de isolamento com
    /// aparência de problema de desempenho.
    /// </remarks>
    public static IServiceCollection AdicionarCache(this IServiceCollection servicos)
    {
        servicos.AddOutputCache(opcoes =>
        {
            opcoes.AddPolicy("AgendaPorAssinante", politica =>
                politica.Expire(TimeSpan.FromSeconds(30))
                        .SetVaryByHeader("Authorization")
                        .Tag("agenda"));
        });

        return servicos;
    }
}
