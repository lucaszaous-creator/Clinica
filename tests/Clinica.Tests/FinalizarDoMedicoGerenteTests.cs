using Bunit;
using Clinica.Application;
using Clinica.Application.Modelos;
using Clinica.Domain;
using Clinica.Domain.Entities;
using Clinica.Infrastructure;
using Clinica.Ui.Blazor.Componentes;
using Clinica.Ui.Blazor.Hospedagem;
using Clinica.Ui.Blazor.Telas;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Clinica.Tests;

/// <summary>
/// O FINALIZAR DO MÉDICO QUE TAMBÉM É GERENTE (dez/2026, caso real na clínica): ele escrevia a evolução, finalizava e
/// o "Concluir sessão" do perfil Gerente encerrava SEM gravar a folha — a evolução só entrava horas depois, pela
/// conclusão automática por prazo, em nome do sistema. A regra (<see cref="FinalizacaoDaSessao.Modo"/>) e a TELA do
/// paciente de verdade, clicada: o mesmo clique grava a evolução em nome de quem escreveu e encerra. Dados fictícios.
/// </summary>
[Collection(ColecaoDiagnostico.Nome)]
public sealed class FinalizarDoMedicoGerenteTests : IClassFixture<BancoDasTelas>, IDisposable
{
    private static readonly TimeSpan Prazo = TimeSpan.FromSeconds(20);
    private readonly BancoDasTelas _banco;

    public FinalizarDoMedicoGerenteTests(BancoDasTelas banco)
    {
        _banco = banco;
        var ptBr = new System.Globalization.CultureInfo("pt-BR");
        System.Globalization.CultureInfo.CurrentCulture = ptBr;
        System.Globalization.CultureInfo.CurrentUICulture = ptBr;
    }

    public void Dispose() => new SessaoUsuario().Entrar(new UsuarioSistema());

    // ==================== A regra ====================

    [Theory]
    [InlineData(PerfilAcesso.Profissional, 2, 2, true, true, ModoDeFinalizar.ComoMedico)]
    [InlineData(PerfilAcesso.Gerente, 2, 2, true, true, ModoDeFinalizar.ComoMedico)]       // o médico-gerente no PRÓPRIO horário
    [InlineData(PerfilAcesso.Gerente, 2, 2, false, false, ModoDeFinalizar.ComoMedico)]
    [InlineData(PerfilAcesso.Gerente, null, 2, false, true, ModoDeFinalizar.GerenteConclui)]
    [InlineData(PerfilAcesso.Gerente, 3, 2, false, true, ModoDeFinalizar.GerenteConclui)]  // o horário é de outro
    [InlineData(PerfilAcesso.Gerente, 3, 2, true, true, ModoDeFinalizar.GerenteSalvaEConclui)]
    [InlineData(PerfilAcesso.Gerente, null, 2, true, false, ModoDeFinalizar.GerenteNaoPodeSalvar)]
    [InlineData(PerfilAcesso.Gerente, null, null, true, true, ModoDeFinalizar.GerenteSalvaEConclui)] // sem profissional: não é "o próprio"
    public void Quem_finaliza_decide_como(PerfilAcesso perfil, int? doUsuario, int? doHorario, bool textoNaoSalvo,
        bool podeEditar, ModoDeFinalizar esperado)
        => Assert.Equal(esperado, FinalizacaoDaSessao.Modo(perfil, doUsuario, doHorario, textoNaoSalvo, podeEditar));

    [Fact]
    public void Gerente_no_proprio_horario_nao_e_tratado_como_gerente()
    {
        Assert.False(FinalizacaoDaSessao.ComoGerente(PerfilAcesso.Gerente, 2, 2));
        Assert.True(FinalizacaoDaSessao.ComoGerente(PerfilAcesso.Gerente, 3, 2));
        Assert.False(FinalizacaoDaSessao.ComoGerente(PerfilAcesso.Profissional, 3, 2));
    }

    // ==================== A tela, clicada ====================

    // A espera é pela TELA (o aviso de conclusão, o diálogo), nunca pelo banco: o banco das telas é UMA
    // SqliteConnection, e ler por ela da thread do teste enquanto o Finalizar grava numa transação pela mesma
    // conexão travava o lote do CI para sempre. O banco só é lido depois que a tela disse que terminou.
    // O Timeout faz um travamento futuro reprovar em 2 min, em vez de prender o CI.

    [Fact(Timeout = 120_000)]
    public async Task Medico_gerente_finaliza_com_texto_nao_salvo_e_a_evolucao_grava_em_nome_dele_no_mesmo_clique()
    {
        var (paciente, agendamento, profissionalId) = Semear();
        var medicoGerente = Usuario(PerfilAcesso.Gerente, profissionalId);
        new SessaoUsuario().Entrar(medicoGerente);
        using var ctx = Contexto();
        var tela = Abrir(ctx, paciente, agendamento);
        var dialogos = ctx.Services.GetRequiredService<Dialogos>();

        tela.WaitForAssertion(() => Assert.True(Botao(tela, "Salvar e finalizar") is { } b && !b.HasAttribute("disabled")), Prazo);
        Assert.Null(Botao(tela, "Concluir sessão")); // o rótulo é o do médico
        await DigitarAsync(tela, "Dor lombar melhor após a sessão. Mantida a conduta.");
        Botao(tela, "Salvar e finalizar")!.Click();

        tela.WaitForAssertion(() => Assert.True(tela.Markup.Contains("Sessão concluída") || dialogos.Atual is not null), Prazo);
        Assert.Null(dialogos.Atual); // nenhuma pergunta de gerente
        using var db = Db();
        Assert.NotNull(db.Agendamentos.AsNoTracking().Single(a => a.Id == agendamento.Id).FimAtendimentoEm);
        var evolucao = db.Evolucoes.AsNoTracking().Single(e => e.PacienteId == paciente.Id);
        Assert.Equal("Dor lombar melhor após a sessão. Mantida a conduta.", evolucao.TextoEvolucao);
        Assert.Equal(medicoGerente.Login, evolucao.CriadoPor);
        Assert.Contains(db.Auditoria.AsNoTracking(), a => a.Acao == "EvolucaoRegistrada" && a.PacienteId == paciente.Id);
    }

    [Fact(Timeout = 120_000)]
    public async Task Gerente_conclui_sessao_de_outro_com_texto_nao_salvo_grava_antes_de_concluir()
    {
        var (paciente, agendamento, _) = Semear();
        var gerente = Usuario(PerfilAcesso.Gerente, profissionalId: null);
        new SessaoUsuario().Entrar(gerente);
        using var ctx = Contexto();
        var tela = Abrir(ctx, paciente, agendamento);
        var dialogos = ctx.Services.GetRequiredService<Dialogos>();

        tela.WaitForAssertion(() => Assert.True(Botao(tela, "Concluir sessão") is { } b && !b.HasAttribute("disabled")), Prazo);
        await DigitarAsync(tela, "Complemento escrito pela direção.");
        Botao(tela, "Concluir sessão")!.Click();

        tela.WaitForAssertion(() => Assert.NotNull(dialogos.Atual), Prazo);
        Assert.Equal(FinalizacaoDaSessao.PerguntaGerenteSalvaTitulo, dialogos.Atual!.Titulo);
        await tela.InvokeAsync(() => dialogos.Responder(dialogos.Atual!, true));

        tela.WaitForAssertion(() => Assert.Contains("Sessão concluída", tela.Markup), Prazo);
        using var db = Db();
        Assert.NotNull(db.Agendamentos.AsNoTracking().Single(a => a.Id == agendamento.Id).FimAtendimentoEm);
        var evolucao = db.Evolucoes.AsNoTracking().Single(e => e.PacienteId == paciente.Id);
        Assert.Equal("Complemento escrito pela direção.", evolucao.TextoEvolucao);
        Assert.Equal(gerente.Login, evolucao.CriadoPor);
    }

    // ==================== Apoio ====================

    private IRenderedComponent<TelaDoPaciente> Abrir(TestContext ctx, Paciente paciente, Agendamento agendamento)
    {
        ctx.Services.GetRequiredService<PedidoDaTelaDoPaciente>().Definir(
            new PacienteNoPosto(paciente.Id, paciente.Nome, agendamento.Id, null, DateOnly.FromDateTime(agendamento.DataHora)),
            TelaDoPacienteNaTela.Atendimento);
        return ctx.RenderComponent<TelaDoPaciente>();
    }

    /// <summary>O que o módulo JS do editor faz a cada tecla: devolve os trechos lidos do campo.</summary>
    private static async Task DigitarAsync(IRenderedFragment f, string texto)
    {
        f.WaitForAssertion(() => Assert.NotEmpty(f.FindComponents<EditorTextoClinico>()), Prazo);
        var editor = f.FindComponent<EditorTextoClinico>();
        await editor.InvokeAsync(() => editor.Instance.Mudou([new TrechoTexto(texto)]));
    }

    private static AngleSharp.Dom.IElement? Botao(IRenderedFragment f, string rotulo)
        => f.FindAll("button").FirstOrDefault(b => b.TextContent.Trim() == rotulo);

    private UsuarioSistema Usuario(PerfilAcesso perfil, int? profissionalId)
    {
        var marca = Guid.NewGuid().ToString("N")[..10];
        using var db = Db();
        var u = new UsuarioSistema
        {
            Nome = $"Usuário {marca}", Login = $"u{marca}", Perfil = perfil, ProfissionalId = profissionalId,
            Ativo = true, CriadoEm = DateTime.Today
        };
        db.Add(u);
        db.SaveChanges();
        return u;
    }

    /// <summary>Um profissional, um paciente particular e um horário de HOJE, PRÓPRIOS do teste.</summary>
    private (Paciente Paciente, Agendamento Agendamento, int ProfissionalId) Semear()
    {
        var marca = Guid.NewGuid().ToString("N")[..10];
        using var db = Db();
        var prof = new Profissional { Nome = $"Dr. Finaliza {marca}", NomeCurto = $"Finaliza {marca}" };
        var paciente = new Paciente { Nome = $"Paciente Finaliza {marca}", ConvenioCodigo = "Particular" };
        db.AddRange(prof, paciente);
        db.SaveChanges();
        var ag = new Agendamento
        {
            PacienteId = paciente.Id, ProfissionalId = prof.Id, DataHora = DateTime.Today.AddHours(9),
            ModalidadePrevista = ModalidadeAtendimento.AcupunturaSimples,
            ModalidadeCodigo = nameof(ModalidadeAtendimento.AcupunturaSimples), Status = StatusAgendamento.Agendado,
            DuracaoMinutos = 30, CriadoPor = "teste", CriadoEm = DateTime.Today
        };
        db.Add(ag);
        db.SaveChanges();
        return (paciente, ag, prof.Id);
    }

    private ClinicaDbContext Db() => new(new DbContextOptionsBuilder<ClinicaDbContext>().UseSqlite(_banco.Conexao).Options);

    private TestContext Contexto()
    {
        var ctx = new TestContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddClinica("Host=teste;Database=teste");
        foreach (var d in ctx.Services.Where(d =>
                     d.ServiceType == typeof(DbContextOptions<ClinicaDbContext>) ||
                     d.ServiceType == typeof(DbContextOptions) ||
                     d.ServiceType == typeof(ClinicaDbContext)).ToList())
            ctx.Services.Remove(d);
        ctx.Services.AddDbContext<ClinicaDbContext>(o => o.UseSqlite(_banco.Conexao));
        ctx.Services.AddTelasBlazor();
        ctx.Services.AddSingleton<IHostDaTela>(new HostMudo());
        return ctx;
    }

    private sealed class HostMudo : IHostDaTela
    {
        public Task<string?> ExportarCsvAsync(IReadOnlyList<string> c, IReadOnlyList<IReadOnlyList<string>> l, string n) => Task.FromResult<string?>(null);
        public Task<string?> SalvarEAbrirAsync(byte[] c, string n, string f, string e) => Task.FromResult<string?>(null);
        public Task<ArquivoEscolhido?> EscolherArquivoAsync(string f, string t) => Task.FromResult<ArquivoEscolhido?>(null);
        public Task<bool> CopiarAsync(string texto) => Task.FromResult(true);
        public Task<bool> NavegarAsync(string chave) => Task.FromResult(false);
        public Task<bool> AbrirEnderecoAsync(string url) => Task.FromResult(false);
        public Task<bool> AbrirFichaDoPacienteAsync(int pacienteId) => Task.FromResult(false);
        public Task<string?> PerguntarOndeSalvarAsync(string n, string f, string e) => Task.FromResult<string?>(null);
        public Task<string?> PerguntarPastaAsync(string t) => Task.FromResult<string?>(null);
        public Task<string?> GravarArquivoAsync(string c, byte[] b) => Task.FromResult<string?>(null);
    }
}
