using AngleSharp.Dom;
using Bunit;
using Clinica.Application.Abstracoes;
using Clinica.Domain.Entities;
using Clinica.Infrastructure;
using Clinica.Ui.Blazor.Componentes;
using Clinica.Ui.Blazor.Hospedagem;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PreviaBlazor;
using Xunit;

namespace Clinica.Tests;

/// <summary>
/// A TELA DE WHATSAPP DIZ A VERDADE (25/10/2026, §14 de docs/whatsapp-nativo-implementacao.md): a mesma
/// <see cref="Raiz"/>, as mesmas sementes e o mesmo CRM de mentira de <see cref="TelasBlazorAbremTests"/>, clicando o
/// que a secretária clica. Afirma o que a tela MOSTRA e o que chega ao CRM:
/// <list type="bullet">
/// <item>o pedido de transferência para quem recebe (selo na linha, aviso, Aceitar) e para quem pede (o formulário
/// sem nada marcado, "Aguardando o aceite", Cancelar);</item>
/// <item>uma palavra por estado ("Sem resposta" na linha, na coluna e no aviso) e uma porta por pergunta (o que o aviso
/// oferece não se repete no horário da coluna);</item>
/// <item>a conversa sem ficha conferida com o telefone no título e o nome do perfil rotulado.</item>
/// </list>
/// </summary>
[Collection(ColecaoDiagnostico.Nome)]
public sealed class RegrasDoWhatsAppNaTelaTests : IClassFixture<BancoDasTelas>, IDisposable
{
    private static readonly TimeSpan Prazo = TimeSpan.FromSeconds(20);
    private readonly TestContext _ctx = new();

    public RegrasDoWhatsAppNaTelaTests(BancoDasTelas banco)
    {
        var ptBr = new System.Globalization.CultureInfo("pt-BR");
        System.Globalization.CultureInfo.CurrentCulture = ptBr;
        System.Globalization.CultureInfo.CurrentUICulture = ptBr;
        new SessaoUsuario().Entrar(banco.Gerente);

        _ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        _ctx.Services.AddClinica("Host=teste;Database=teste");
        foreach (var d in _ctx.Services.Where(d =>
                     d.ServiceType == typeof(DbContextOptions<ClinicaDbContext>) ||
                     d.ServiceType == typeof(DbContextOptions) ||
                     d.ServiceType == typeof(ClinicaDbContext)).ToList())
            _ctx.Services.Remove(d);
        _ctx.Services.AddDbContext<ClinicaDbContext>(o => o.UseSqlite(banco.Conexao));
        _ctx.Services.AddTelasBlazor();
        _ctx.Services.AddSingleton<IHostDaTela>(new HostMudo());
        CrmDeMentira.Registrar(_ctx.Services);
    }

    public void Dispose()
    {
        new SessaoUsuario().Entrar(new UsuarioSistema());
        _ctx.Dispose();
    }

    private CrmDeMentira Crm => (CrmDeMentira)_ctx.Services.GetRequiredService<IClienteDoCrm>();

    private IRenderedComponent<Raiz> Abrir()
    {
        var tipo = typeof(IHostDaTela).Assembly.GetType("Clinica.Ui.Blazor.Telas.ConversasDoWhatsApp")!;
        var tela = _ctx.RenderComponent<Raiz>(p => p.Add(r => r.Tela, tipo));
        tela.WaitForAssertion(() => tela.FindAll(".wa-linha").Should().NotBeEmpty(), Prazo);
        return tela;
    }

    private static IElement Linha(IRenderedComponent<Raiz> tela, string texto)
    {
        NaAbaDe(tela, texto);
        return tela.FindAll(".wa-linha").First(e => e.TextContent.Contains(texto, StringComparison.Ordinal));
    }

    private static void AbrirConversa(IRenderedComponent<Raiz> tela, string daLinha, string noTitulo)
    {
        tela.Clicar(() => Linha(tela, daLinha));
        tela.WaitForAssertion(() => tela.Find(".wa-cab-quem h2").TextContent.Should().Contain(noTitulo), Prazo);
    }

    private static IElement Botao(IRenderedFragment onde, string css, string rotulo)
        => onde.FindAll(css).First(b => b.TextContent.Trim().EndsWith(rotulo, StringComparison.Ordinal));

    [Fact]
    public void Quem_recebe_o_pedido_ve_o_selo_o_aviso_e_aceita_e_a_conversa_passa_a_ser_dela()
    {
        var tela = Abrir();
        Linha(tela, PessoasDoWhatsApp.Lucia.Nome).QuerySelector(".wa-linha-rodape .selo")!.TextContent.Should().Be("Transferência para você");

        // Sem ficha conferida (item 16): o título é o telefone e o nome do perfil vem rotulado.
        AbrirConversa(tela, PessoasDoWhatsApp.Lucia.Nome, "(22) 99588-1414");
        tela.Find(".wa-cab-meta").TextContent.Should().Contain($"{PessoasDoWhatsApp.Lucia.Nome} (nome no WhatsApp)");
        tela.WaitForAssertion(() => tela.Find(".wa-acao strong").TextContent.Should().Be("Bruna Reis quer passar esta conversa para você."), Prazo);

        tela.Clicar(() => Botao(tela, ".wa-acao button", "Aceitar"));

        tela.WaitForAssertion(() => tela.FindAll(".wa-acao strong").Should().NotContain(e => e.TextContent.Contains("quer passar")), Prazo);
        tela.Find(".wa-faixa").TextContent.Should().Contain("Com você");
    }

    [Fact]
    public void Quem_pede_escolhe_sem_nada_marcado_e_ve_aguardando_o_aceite_ate_cancelar()
    {
        var tela = Abrir();
        // O Roberto está com a Ana e não tem aviso de confirmação (o "não vem" da Maria viria antes da espera).
        AbrirConversa(tela, PessoasDoWhatsApp.Roberto.Nome, PessoasDoWhatsApp.Roberto.Nome);
        // Transferir mora no ⋮ do cabeçalho desde a F1 (nov/2026).
        tela.Clicar(() => tela.Find("button[data-acao='menu']"));
        tela.Clicar(() => ItemDoMenu(tela, "Transferir…"));
        tela.WaitForAssertion(() => tela.Find(".modal .wa-opcoes"), Prazo);

        // Nada vem marcado (item 20): sem escolher, o botão não transfere.
        tela.FindAll(".modal input[type=radio]").Should().OnlyContain(r => !r.HasAttribute("checked"));
        Botao(tela, ".modal-rodape button", "Transferir").HasAttribute("disabled").Should().BeTrue();
        tela.InvokeAsync(() => tela.FindAll(".modal .wa-escolha").First(e => e.TextContent.Contains("Bruna Reis")).QuerySelector("input")!.Change(true))
            .GetAwaiter().GetResult();
        tela.Clicar(() => Botao(tela, ".modal-rodape button", "Enviar o pedido"));

        // A conversa continua com quem pediu, e o aviso diz que espera o aceite (R3/R7).
        tela.WaitForAssertion(() => tela.Find(".wa-acao strong").TextContent.Should().Be("Aguardando o aceite de Bruna Reis."), Prazo);
        tela.Find(".wa-faixa").TextContent.Should().Contain("Com você");
        tela.Clicar(() => tela.Find("button[data-acao='menu']"));
        ItemDoMenu(tela, "Transferir…").GetAttribute("aria-disabled").Should().Be("true", "um pedido por vez");
        ItemDoMenu(tela, "Transferir…").GetAttribute("title").Should().Contain("aguardando o aceite");
        tela.InvokeAsync(() => tela.Find(".menu-contexto-fundo").Click()).GetAwaiter().GetResult();

        tela.Clicar(() => Botao(tela, ".wa-acao button", "Cancelar o pedido"));
        tela.WaitForAssertion(() => tela.FindAll(".wa-acao strong").Should().NotContain(e => e.TextContent.Contains("Aguardando o aceite")), Prazo);
    }

    [Fact]
    public void Sem_resposta_e_a_mesma_palavra_na_linha_na_coluna_e_no_aviso_e_o_aviso_nao_se_repete_no_horario()
    {
        var tela = Abrir();
        Linha(tela, PessoasDoWhatsApp.Carlos.Nome).QuerySelector(".wa-linha-rodape .selo")!.TextContent.Should().StartWith("Sem resposta ·");

        AbrirConversa(tela, PessoasDoWhatsApp.Carlos.Nome, PessoasDoWhatsApp.Carlos.Nome);
        tela.WaitForAssertion(() => tela.Find(".wa-acao strong").TextContent.Should().Contain("sem resposta ao lembrete"), Prazo);
        var horario = tela.FindAll(".wa-horario").First(h => h.QuerySelector(".selo")!.TextContent == "Sem resposta");
        // O aviso já oferece Confirmar e Não vem para este horário: o cartão fica com o resto.
        var rotulos = horario.QuerySelectorAll("button").Select(b => b.TextContent.Trim()).ToList();
        rotulos.Should().NotContain(r => r.EndsWith("Confirmar") || r == "Não vem");
        rotulos.Should().Contain(r => r.EndsWith("Remarcar")).And.Contain("Desmarcar");
        // A confirmação de hoje diz o canal certo: o automático do WhatsApp, não o SMS (item 15). A frase
        // é conferida SEMPRE pela regra; na tela, só quando a sessão do Carlos ainda cai HOJE — o relógio
        // da prévia desloca a semente pela hora em que a suíte roda, e depois das ~18h a sessão das "16:00"
        // vira amanhã e o painel da confirmação de hoje (com razão) não aparece. Era uma falha por horário.
        Clinica.Application.Servicos.WhatsAppDaRecepcaoService.QuemEnviou("CRM · WhatsApp").Should().Be(" pelo número oficial (automático)");
        var ficha = tela.Find(".wa-ficha").TextContent;
        ficha.Should().NotContain("SMS enviado");
        if (RelogioDaPrevia.Em(0, 16, 0).Date == DateTime.Today)
            ficha.Should().Contain("WhatsApp enviado pelo número oficial (automático)");
    }

    // O BOTÃO DIREITO (out/2026): o menu nasce no clique, o item desabilitado diz por quê, e o escolhido chama o mesmo
    // handler da tela. A regra de cada item é do MenuDoWhatsAppTests; aqui, que ele aparece e faz.
    private static void BotaoDireito(IRenderedComponent<Raiz> tela, Func<IElement> achar)
        => tela.InvokeAsync(() => achar().TriggerEventAsync("oncontextmenu", new Microsoft.AspNetCore.Components.Web.MouseEventArgs { ClientX = 200, ClientY = 300 }))
            .GetAwaiter().GetResult();

    private static IElement ItemDoMenu(IRenderedFragment tela, string rotulo)
        => tela.FindAll(".menu-contexto [role=menuitem]").First(b => b.TextContent.Trim() == rotulo);

    [Fact]
    public void Botao_direito_na_lista_mostra_o_menu_da_conversa_e_marca_como_nao_lida()
    {
        var tela = Abrir();
        BotaoDireito(tela, () => Linha(tela, PessoasDoWhatsApp.Roberto.Nome));

        tela.WaitForAssertion(() => tela.Find(".menu-contexto").GetAttribute("aria-label").Should().Be("Ações da conversa"), Prazo);
        // O Roberto está com quem vê: devolve, e o "Assumir" não aparece.
        var rotulos = tela.FindAll(".menu-contexto [role=menuitem]").Select(b => b.TextContent.Trim()).ToList();
        rotulos.Should().Contain(["Abrir", "Devolver à fila", "Transferir…", "Copiar telefone", "Abrir a ficha"]).And.NotContain("Assumir");

        tela.Clicar(() => ItemDoMenu(tela, "Marcar como não lida"));

        tela.WaitForAssertion(() => tela.FindAll(".menu-contexto").Should().BeEmpty(), Prazo);
        tela.WaitForAssertion(() => Linha(tela, PessoasDoWhatsApp.Roberto.Nome).ClassList.Should().Contain("nao-lida"), Prazo);
    }

    [Fact]
    public void Botao_direito_na_mensagem_responde_citando_e_a_citacao_vai_ao_CRM()
    {
        var tela = Abrir();
        AbrirConversa(tela, PessoasDoWhatsApp.Roberto.Nome, PessoasDoWhatsApp.Roberto.Nome);
        BotaoDireito(tela, () => tela.FindAll(".wa-m.recebida .wa-balao").First(b => b.TextContent.Contains("Serve sim")));

        tela.WaitForAssertion(() => tela.Find(".menu-contexto").GetAttribute("aria-label").Should().Be("Ações da mensagem"), Prazo);
        var responder = ItemDoMenu(tela, "Responder");
        if (responder.GetAttribute("aria-disabled") == "true")
        {
            // O relógio da prévia segue a hora da suíte: com a janela de 24 h já fechada, o item diz por quê.
            responder.GetAttribute("title").Should().Contain("Janela de 24 h fechada");
            return;
        }
        tela.Clicar(() => ItemDoMenu(tela, "Responder"));
        tela.WaitForAssertion(() => tela.Find(".wa-rascunho-citacao").TextContent.Should().Contain("Respondendo a Roberto").And.Contain("Serve sim"), Prazo);

        tela.Digitar(() => tela.Find(".wa-escrever textarea"), "Combinado, até lá!");
        tela.Clicar(() => Botao(tela, ".wa-escrever-rodape button", "Enviar"));

        tela.WaitForAssertion(() => tela.FindAll(".wa-rascunho-citacao").Should().BeEmpty(), Prazo);
        var conversa = Crm.AbrirConversaAsync(1, CrmDeMentira.Ids.Roberto).GetAwaiter().GetResult();
        var enviada = conversa.Messages.Last(m => m.Direction == "out");
        enviada.Text.Should().Be("Combinado, até lá!");
        enviada.ReplyToId.Should().Be(conversa.Messages.Last(m => m.Direction == "in" && m.Text == "Serve sim").Id);
        tela.WaitForAssertion(() => tela.FindAll(".wa-m.enviada .wa-citacao").Should().Contain(e => e.TextContent.Contains("Serve sim")), Prazo);
    }

    private sealed class HostMudo : IHostDaTela
    {
        public Task<string?> ExportarCsvAsync(IReadOnlyList<string> cabecalho, IReadOnlyList<IReadOnlyList<string>> linhas, string nomeArquivo) => Task.FromResult<string?>(null);
        public Task<string?> SalvarEAbrirAsync(byte[] conteudo, string nomeSugerido, string filtro, string extensao) => Task.FromResult<string?>(null);
        public Task<ArquivoEscolhido?> EscolherArquivoAsync(string filtro, string titulo) => Task.FromResult<ArquivoEscolhido?>(null);
        public Task<bool> CopiarAsync(string texto) => Task.FromResult(true);
        public Task<bool> NavegarAsync(string chave) => Task.FromResult(false);
        public Task<bool> AbrirEnderecoAsync(string url) => Task.FromResult(false);
        public Task<bool> AbrirFichaDoPacienteAsync(int pacienteId) => Task.FromResult(false);
        public Task<string?> PerguntarOndeSalvarAsync(string n, string f, string e) => Task.FromResult<string?>(null);
        public Task<string?> PerguntarPastaAsync(string t) => Task.FromResult<string?>(null);
        public Task<string?> GravarArquivoAsync(string c, byte[] b) => Task.FromResult<string?>(null);
    }

    /// <summary>Dez/2026: sem "Tudo" — a lista abre em "A atender"; a conversa pode estar em outra aba (Resolvidos, Janela fechada).</summary>
    private static void NaAbaDe(IRenderedComponent<Raiz> tela, string nome)
    {
        foreach (var aba in new[] { "A atender", "Janela fechada", "Resolvidos" })
        {
            if (tela.FindAll(".wa-linha").Any(e => e.TextContent.Contains(nome, StringComparison.Ordinal))) return;
            tela.Clicar(() => tela.FindAll(".wa-abas-situacao button").First(b => b.TextContent.Trim().StartsWith(aba, StringComparison.Ordinal)));
        }
    }
}
