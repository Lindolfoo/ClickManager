using System.Reflection;
using Xunit;

namespace ClickManager.Tests.Architecture;

/// <summary>
/// Testes que verificam a arquitetura, e não o comportamento.
/// </summary>
/// <remarks>
/// A regra de dependência descrita no capítulo de arquitetura é, por si só,
/// apenas uma convenção: nada impede um integrante de referenciar a camada
/// errada em uma tarde apressada, e a revisão humana não costuma pegar isso.
/// Estes testes transformam o diagrama em verificação executável — se a seta
/// for invertida, a construção falha.
/// </remarks>
public sealed class DependenciaTests
{
    private static readonly Assembly Api =
        typeof(ClickManager.Api.Services.IEnsaioService).Assembly;

    private static readonly Assembly Contratos =
        typeof(ClickManager.Contracts.Responses.EnsaioResponse).Assembly;

    [Fact]
    public void Contratos_nao_dependem_da_api()
    {
        var referencias = Contratos.GetReferencedAssemblies()
                                   .Select(a => a.Name)
                                   .ToList();

        Assert.DoesNotContain("ClickManager.Api", referencias);
    }

    [Fact]
    public void Contratos_nao_dependem_de_acesso_a_dados()
    {
        var referencias = Contratos.GetReferencedAssemblies()
                                   .Select(a => a.Name ?? string.Empty)
                                   .ToList();

        Assert.DoesNotContain(referencias,
            nome => nome.StartsWith("Microsoft.EntityFrameworkCore",
                                    StringComparison.Ordinal));
    }

    [Fact]
    public void Dominio_nao_referencia_tipos_de_apresentacao()
    {
        var tiposDeDominio = Api.GetTypes()
            .Where(t => t.Namespace?.Contains(".Domain", StringComparison.Ordinal) == true);

        foreach (var tipo in tiposDeDominio)
        {
            var dependencias = tipo.GetProperties()
                .Select(p => p.PropertyType.Namespace ?? string.Empty)
                .Concat(tipo.GetMethods()
                    .Select(m => m.ReturnType.Namespace ?? string.Empty));

            Assert.DoesNotContain(dependencias,
                ns => ns.StartsWith("Microsoft.AspNetCore.Mvc", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Servicos_de_dominio_expoem_interface()
    {
        var implementacoes = Api.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false }
                     && t.Name.EndsWith("Service", StringComparison.Ordinal));

        foreach (var tipo in implementacoes)
        {
            Assert.True(
                tipo.GetInterfaces().Length > 0,
                $"{tipo.Name} não expõe interface; os controladores passariam " +
                "a depender da classe concreta, inviabilizando a substituição " +
                "em teste.");
        }
    }
}
