# Click Manager

Plataforma de gestão para fotógrafos autônomos e estúdios de pequeno porte,
fornecida em regime de assinatura. Reúne em um único ambiente a agenda, a
carteira de clientes, os contratos, o controle financeiro e a entrega das
imagens, com aplicativo móvel para uso durante o trabalho em campo.

Este repositório contém o código desenvolvido para o **Projeto Integrado
Multidisciplinar IV** do curso de Análise e Desenvolvimento de Sistemas da
Universidade Paulista — Sorocaba, 2026. Ele reúne a versão ampliada do projeto
e a esteira de integração contínua da versão original, cujo código permanece no
histórico do Git.

---

## Base tecnológica

| Camada | Tecnologia |
|---|---|
| Linguagem | C# 14 |
| Plataforma | .NET 10 LTS |
| Serviço de aplicação | ASP.NET Core 10 |
| Persistência | PostgreSQL 16 com EF Core 10 |
| Aplicativo móvel | .NET MAUI (Android e iOS) |
| Tempo real | SignalR |
| Testes | xUnit, WebApplicationFactory, SQLite e PostgreSQL |

## Estrutura da solução

```
ClickManager.sln
├── ClickManager.Api/           serviço de aplicação consumido por todos os clientes
│   ├── Controllers/V1/         contrato estável, consumido pelo painel web
│   ├── Controllers/V2/         contrato novo, consumido pelo aplicativo móvel
│   ├── Services/               regras de negócio e consultas de leitura
│   ├── Data/                   contexto e correspondência com o esquema
│   ├── Domain/                 entidades e invariantes
│   ├── Processing/             fila limitada de processamento de imagens
│   ├── Hubs/                   canal de notificação em tempo real
│   └── Composition/            raiz de composição, um módulo por extensão
├── ClickManager.Contracts/     objetos de transferência compartilhados
├── ClickManager.Mobile/        aplicativo .NET MAUI
├── ClickManager.Web/           painel web e páginas públicas (HTML, CSS e JavaScript)
├── ClickManager.Tests/         testes de integração e de arquitetura
├── database_clickmanager_schema.sql   script completo do banco de dados
└── database/                   migrações aplicadas depois do script principal
```

A biblioteca `ClickManager.Contracts` é referenciada tanto pela API quanto pelo
aplicativo móvel. Qualquer alteração no contrato do servidor produz erro de
compilação no aplicativo, em vez de falha silenciosa em tempo de execução.

---

## Como executar

### Tudo com Docker

```bash
cp .env.example .env    # preencha POSTGRES_PASSWORD e JWT_KEY
docker compose -f docker-compose.yml -f docker-compose.demo.yml up --build
```

Painel em `http://localhost:5500` e API em `http://localhost:5000`. O banco é
criado na primeira subida. O segundo arquivo acrescenta contas de demonstração
com senha pública: **em produção, use só `docker compose up --build`**, que cria
o banco vazio.

### Banco de dados

```bash
createdb clickmanager
psql -d clickmanager -f database_clickmanager_schema.sql
psql -d clickmanager -f database/001_painel_web.sql
psql -d clickmanager -f database/002_expurgo_auditoria.sql

# opcional, só em desenvolvimento: contas de demonstração
psql -d clickmanager -f database/demo/dados_demonstracao.sql
```

A migração `001_painel_web.sql` acrescenta a foto e o banner do perfil e o
link revogável da galeria. A `002_expurgo_auditoria.sql` apaga da auditoria os
dados de contas excluídas, inclusive as antigas. Ambas podem ser executadas mais
de uma vez.

O script cria 10 tabelas, 8 chaves estrangeiras, 17 restrições de verificação,
6 tipos enumerados, 26 índices, 9 funções, 5 procedimentos armazenados,
10 gatilhos e 2 visões. Ele nunca apaga dados: para recomeçar, recrie o banco.

### Serviço de aplicação

```bash
cp ClickManager.Api/appsettings.Development.example.json ClickManager.Api/appsettings.Development.json
# edite a senha do banco e troque Jwt:Chave por uma sequência aleatória
dotnet restore
dotnet run --project ClickManager.Api      # http://localhost:5000
```

Segredos não vão para o repositório: `appsettings.Development.json` é local
(está no `.gitignore`). Em produção, a configuração vem de variáveis de
ambiente, por exemplo `ConnectionStrings__Principal`, `Jwt__Chave`,
`App__UrlPainel`, `Cors__OrigensPermitidas__0` e `Email__Servidor`.

Sem `Email:Servidor` configurado, os e-mails (recuperação de senha, aviso de
novo interessado) não são enviados: o conteúdo aparece no log da API, de
onde o link pode ser copiado durante o desenvolvimento.

Autenticação: `POST /api/auth/login` devolve o token; `GET /api/auth/me`
devolve o fotógrafo da sessão. Contas da carga de demonstração:

| E-mail | Senha |
|---|---|
| henrique@clickmanager.com.br | clickmanager2026 |
| mariana@clickmanager.com.br | clickmanager2026 |

### Painel web

O painel é estático (sem etapa de compilação). Sirva a pasta em
`http://localhost:5500`, a origem liberada no CORS de desenvolvimento:

```bash
cd ClickManager.Web
python3 -m http.server 5500
```

Abra `http://localhost:5500/login.html`. Quando servido em `localhost`, o
painel chama a API em `http://localhost:5000/api`; em produção, o endereço
fica na variável `API` no início de cada página. O `Dockerfile` da pasta
publica o painel com nginx.

### Aplicativo móvel

```bash
dotnet workload install maui
dotnet build ClickManager.Mobile -t:Run -f net10.0-android
```

No emulador Android, o endereço da API é `http://10.0.2.2:5000/`.

### Testes

```bash
dotnet test ClickManager.Tests
```

Por padrão a suíte usa SQLite, sem depender de nada instalado. Para rodá-la no
PostgreSQL real, com os gatilhos de produção, aponte para um servidor descartável:

```bash
docker run -d --rm --name cm-testes -e POSTGRES_PASSWORD=teste -p 55432:5432 postgres:16-alpine
CM_TESTES_POSTGRES="Host=localhost;Port=55432;Username=postgres;Password=teste" dotnet test ClickManager.Tests
```

A integração contínua executa as duas formas.

---

## Decisões de projeto registradas

**Identificador do assinante lido do token.** Nenhuma rota recebe o
identificador do fotógrafo como parâmetro: ele é extraído da declaração contida
no token de acesso. A decisão corrige, na origem, a classe de falha de controle
de acesso conhecida como referência direta insegura a objeto.

**Sessão amarrada à senha.** O token leva um resumo do hash da senha, conferido a
cada requisição. Trocar ou redefinir a senha, ou excluir a conta, encerra na hora
as sessões abertas, sem manter uma lista de tokens revogados.

**Regras críticas também no banco.** Conflito de agenda, prazo de cancelamento,
idempotência de pagamento e imutabilidade de contrato assinado são aplicados por
procedimentos e gatilhos no PostgreSQL. Como mais de um cliente consome os
mesmos dados, uma regra implementada apenas na aplicação poderia ser contornada
por qualquer caminho alternativo de escrita.

**Operação sem conexão no aplicativo.** A leitura responde primeiro a partir do
banco local e atualiza em segundo plano; a escrita vai para uma fila com chave
de idempotência gerada no instante da ação do usuário, não no envio. O
reprocessamento após queda de conexão não duplica lançamentos financeiros.

**Versionamento sem quebrar o consumidor anterior.** A v1 permanece congelada
para o painel web em produção; a v2 introduz envelope de paginação para o
aplicativo. As duas compartilham o mesmo serviço de domínio — o que difere é
apenas a forma da resposta. Há testes que falham caso uma mudança destinada à
v2 alcance a v1.

**Tempos de vida explícitos no contêiner.** O contexto de dados é `Scoped` e os
serviços que dependem dele também, para evitar dependência cativa. O consumidor
em segundo plano cria um escopo próprio por item processado.

**Fila limitada em vez de ilimitada.** Sob carga sustentada, uma fila sem limite
apenas adia a falha até o processo ser encerrado por consumo de memória. Com
limite, a recusa é imediata, explícita e visível nas métricas.

---

## Estado da verificação

O esquema do banco foi executado e conferido contra uma instância real do
PostgreSQL 16, conforme a seção seguinte.

O código em C# compila sem avisos (o projeto trata aviso como erro) e a suíte
de testes passa por completo: 124 testes, entre arquitetura, compatibilidade de
versões, os recursos de gestão (agenda, clientes, pagamentos, contratos,
disponibilidade, perfil e galeria) e os do painel web (cadastro, recuperação
de senha, exclusão de conta, contato e link revogável). As rotas também foram
exercitadas contra o PostgreSQL real; o aplicativo foi executado em emulador
Android e o painel web, no Firefox.

Ensaio com contrato assinado ou pagamento recebido não pode ser excluído, apenas
cancelado. A exclusão da conta remove todos os registros e arquivos do fotógrafo.
Um gatilho apaga também as cópias guardadas em `auditoria_eventos` e deixa só o
registro de que a conta foi excluída, sem dados pessoais. Ensaio excluído
isoladamente continua na auditoria enquanto a conta existir.

---

## Verificação do banco de dados

O script foi executado contra uma instância real do PostgreSQL 16 e cada regra
foi submetida a uma tentativa deliberada de violação:

| Caso verificado | Resultado |
|---|---|
| Agendar ensaio em horário já ocupado | recusado |
| Registrar o mesmo pagamento duas vezes com a mesma chave | um único lançamento |
| Cancelar ensaio com menos de 24 h sem justificativa | recusado |
| Registrar pagamento em ensaio de outro assinante | recusado |
| Alterar o conteúdo de contrato já assinado | recusado |
| Cadastrar faixa de disponibilidade sobreposta | recusado |
| Quitar integralmente um ensaio agendado | promovido a confirmado |

---

## Estado atual

O banco de dados está construído e verificado. O serviço de aplicação atende
todos os recursos consumidos pelo aplicativo móvel:

| Área | Recursos |
|---|---|
| Autenticação | `POST /api/auth/login`, `GET /api/auth/me`, `PUT /api/auth/profile`, `PUT /api/auth/senha` |
| Ensaios | `GET /api/v1/ensaios/agenda`, `GET /api/v2/ensaios/agenda`, `GET /api/v2/ensaios/{id}`, `POST /api/ensaios`, `PUT`/`DELETE /api/ensaios/{id}`, `POST /api/ensaios/{id}/status`, `POST /api/ensaios/cancelar`, `GET /api/ensaios/indicadores` |
| Clientes | `GET`, `POST /api/clientes`, `PUT`/`DELETE /api/clientes/{id}` (exclui só cliente sem ensaios) |
| Pagamentos | `GET`, `POST /api/pagamentos` (idempotente pela chave enviada; pago ou pendente), `PATCH /api/pagamentos/{id}/confirmar` |
| Contratos | `GET`, `POST /api/contratos`, `PATCH /api/contratos/{id}/assinar` |
| Disponibilidade | `GET`, `PUT /api/disponibilidade` |
| Portfólio | `GET /api/portfolio`, `POST /api/portfolio/upload`, `PUT /api/portfolio/ordem`, `DELETE /api/portfolio/{id}` |
| Galeria | `POST /api/v2/ensaios/{id}/imagens`, `GET /api/galeria/{ensaioId}`, `DELETE /api/galeria/imagens/{id}`, `GET`/`POST`/`DELETE /api/galeria/{ensaioId}/link` |
| Galeria pública | `GET /api/galeria-publica/{token}` — dados da página `galeria-publica.html`, aberta pelo cliente final; o link é revogável e expira no prazo definido no perfil |
| Conta | `POST /api/auth/register`, `POST /api/auth/forgot-password`, `POST /api/auth/reset-password`, `DELETE /api/auth/me` (exclusão definitiva, LGPD), `POST`/`DELETE /api/auth/foto`, `PUT /api/auth/banner`, `POST /api/auth/banner-imagem` |
| Contato | `POST /api/contato` — interessado da página pública (tabela `leads`) |

As enumerações trafegam como texto (`"Pago"`, `"Agendado"`); números também
são aceitos na entrada. As rotas abertas (login, cadastro, recuperação de
senha e contato) têm limite de 10 tentativas por minuto por endereço.

As imagens enviadas ficam na pasta `armazenamento/` (em produção, um volume) e
são servidas em `/galerias/...` e `/portfolio/...`. A publicação nas lojas e a
verificação em aparelhos de diferentes fabricantes não integram o escopo desta
etapa.

## Documentação

O relatório completo do projeto acompanha este código em arquivo separado.

## Equipe

Eduardo Matheus do Amaral Alves · Henrique Rodrigues Lindolfo ·
Matheus Fernandes Pereira · Matheus Sousa Ribeiro ·
Nicollas Abreu Svidevska de Camargo · Vitor Roma Cunha Santos

Orientador: Prof. Esp. Reverdan Sparinger
Universidade Paulista — Sorocaba, 2026

## Licença

Todos os direitos reservados aos autores listados acima. O código está público
apenas para consulta; veja [LICENSE](LICENSE). As fontes do aplicativo seguem as
próprias licenças, em `ClickManager.Mobile/Resources/Licencas/`.
