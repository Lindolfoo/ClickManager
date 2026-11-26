# ClickManager.Mobile

Aplicativo móvel do Click Manager, construído em .NET MAUI para Android e iOS.
Projeto desenvolvido como parte da Etapa 5 do Projeto Integrado Multidisciplinar IV.

## Por que .NET MAUI

A equipe já domina C# e mantém a API em ASP.NET Core. Adotar MAUI permitiu
reaproveitar a linguagem, as ferramentas e — por meio da biblioteca
`ClickManager.Contracts` — os próprios objetos de transferência usados pelo
servidor. Uma alternativa em outra linguagem exigiria redeclarar todos esses
contratos, criando duas definições do mesmo domínio e um ponto permanente de
divergência.

## Estrutura

```
ClickManager.Mobile/
├── Views/          telas em XAML
├── ViewModels/     lógica de apresentação (padrão MVVM)
├── Services/       acesso à API, autenticação e fila de sincronização
├── Storage/        banco local SQLite e cofre de token
└── Resources/      paleta e estilos herdados do painel web
```

## Telas

O aplicativo cobre as mesmas seções do painel web, organizadas em cinco abas.

| Aba | Telas | Sem conexão |
|---|---|---|
| Início | indicadores, agenda da semana, atalhos para agendar, cadastrar cliente e registrar pagamento | sim, calculado a partir da base local |
| Agenda | lista com filtros (próximos, realizados, cancelados), detalhe do ensaio, agendamento e edição, cancelamento | leitura sim; agendar exige conexão |
| Clientes | busca, ficha com histórico, cadastro e edição, ligar, WhatsApp e e-mail | leitura sim; cadastro exige conexão |
| Financeiro | totais, histórico de pagamentos, registro de pagamento | registro sim, com fila e idempotência |
| Mais | contratos (gerar e registrar assinatura), galeria do ensaio (enviar, remover, compartilhar), disponibilidade, portfólio, perfil e senha, tema claro ou escuro, sair | não |

Os ícones das abas e dos botões usam a mesma família do menu lateral do painel
(Bootstrap Icons, licença MIT, em `Resources/Licencas`).

## Decisões registradas

**Token no cofre do sistema operacional.** O armazenamento seguro delega ao
Keystore no Android e ao Keychain no iOS. O token nunca vai para preferências
comuns nem para o banco local.

**Identificador do fotógrafo lido do token.** Nenhuma requisição envia o
identificador como parâmetro. Essa decisão corrige, na origem, a classe de
falha de controle de acesso identificada na auditoria do semestre anterior.

**Leitura primeiro do cache, depois da rede.** A tela nunca fica em branco por
falta de conexão: o banco local responde de imediato e a atualização chega
quando houver rede.

**Fila de operações com chave de idempotência.** A chave é gerada no instante
da ação do fotógrafo, não no envio. O reprocessamento da fila após uma queda de
conexão não duplica lançamentos financeiros.

**Última escrita vence, exceto no financeiro.** Conflitos são resolvidos pelo
carimbo de tempo mais recente. Pagamentos fogem à regra: são sempre
acrescentados, nunca sobrescritos pelo cliente.

## Como executar

```bash
dotnet workload install maui
dotnet restore
dotnet build -t:Run -f net10.0-android
```

O endereço da API é definido em `MauiProgram.cs`. Para apontar a um servidor
local, use `http://10.0.2.2:5000/` no emulador Android.
