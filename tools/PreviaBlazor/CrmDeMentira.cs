// Dados FICTÍCIOS da prévia — nenhuma pessoa real, nenhum telefone real.
using System.IO;
using System.Globalization;
using System.Text;
using Clinica.Application.Abstracoes;
using Clinica.Application.Servicos;
using Clinica.Crm.Contracts;
using Clinica.Infrastructure;
using Clinica.Infrastructure.Crm;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace PreviaBlazor;

/// <summary>
/// As pessoas das conversas do WhatsApp (o roteiro de <c>docs/mockups/whatsapp-nativo/app.js</c>):
/// UM lugar para o nome e o telefone, que a semente usa para criar as fichas e o
/// <see cref="CrmDeMentira"/> usa para achá-las. Terezinha e Pedro têm o MESMO telefone (o caso
/// "duas fichas — conferir"); o novo contato não tem ficha nenhuma.
/// </summary>
public static class PessoasDoWhatsApp
{
    public sealed record Pessoa(string Nome, string Telefone)
    {
        /// <summary>O número como o CRM guarda: 55 + DDD + número, só dígitos.</summary>
        public string NoCrm => "55" + new string(Telefone.Where(char.IsAsciiDigit).ToArray());
    }

    // As conversas.
    public static readonly Pessoa Maria = new("Maria das Graças Silva", "(22) 99876-5432");
    public static readonly Pessoa NovoContato = new("", "(22) 99712-0045");
    public static readonly Pessoa Terezinha = new("Terezinha Souza", "(22) 98811-2233");
    public static readonly Pessoa Pedro = new("Pedro Henrique Souza", "(22) 98811-2233");
    public static readonly Pessoa Carlos = new("Carlos Eduardo Mota", "(22) 99133-7788");
    public static readonly Pessoa Joao = new("João Batista Ferreira", "(22) 99650-1010");
    public static readonly Pessoa Roberto = new("Roberto Lima", "(22) 99240-3344");
    public static readonly Pessoa Fernanda = new("Fernanda Nogueira", "(22) 99877-4455");
    public static readonly Pessoa Antonio = new("Antônio Carvalho", "(22) 99333-9090");
    public static readonly Pessoa Alzira = new("Alzira Pinto", "(22) 99501-2020");
    /// <summary>Escreveu de um número que não está em ficha nenhuma; a etiqueta do @SemDor pede atenção (reação ao tratamento).</summary>
    public static readonly Pessoa Lucia = new("Lúcia Andrade", "(22) 99588-1414");

    // Só a retenção (sem conversa no CRM: a tela a cria em memória ao abrir — PR 4).
    public static readonly Pessoa Sebastiao = new("Sebastião Ramos", "(22) 99120-4477");
    public static readonly Pessoa Helena = new("Helena Marques", "(22) 99877-0101");
    public static readonly Pessoa Marcos = new("Marcos Vinícius Teles", "(22) 99311-8899");
    public static readonly Pessoa Rita = new("Rita de Cássia Lopes", "(22) 99455-6677");
    public static readonly Pessoa Felipe = new("Felipe Arantes", "(22) 99222-3131");
    public static readonly Pessoa Claudia = new("Cláudia Reis", "(22) 99666-0202");
    public static readonly Pessoa Ines = new("Inês Barreto", "(22) 99700-1234");
    public static readonly Pessoa Geraldo = new("Geraldo Nunes", "(22) 99100-9900");
}

/// <summary>
/// O RELÓGIO da prévia do WhatsApp. O mockup "nasce" às 10:12; aqui tudo é deslocado pelo
/// mesmo tanto (<see cref="Deslocamento"/>, arredondado PARA BAIXO em meia hora) para que a
/// tela pareça viva em qualquer hora de qualquer dia: o que no mockup é "hoje 09:58" fica
/// 14 minutos (ou até 44) antes do momento em que a prévia subiu, e a sessão "hoje 14:00"
/// fica de 3 h 18 a 3 h 48 depois — sempre no futuro, sempre num horário redondo.
/// Capturado UMA vez por processo: a semente (que roda antes) e o CRM de mentira (criado
/// depois) leem o mesmo instante, e dentro de uma execução tudo é determinístico.
/// </summary>
public static class RelogioDaPrevia
{
    private static readonly DateTime inicio = DateTime.Now;
    private static readonly TimeSpan meiaHora = TimeSpan.FromMinutes(30);

    /// <summary>O instante em que a prévia (ou a suíte) começou.</summary>
    public static DateTime Inicio => inicio;

    /// <summary>Quanto o "10:12 de hoje" do mockup foi deslocado: múltiplo de 30 min, nunca para depois do início.</summary>
    public static TimeSpan Deslocamento
    {
        get
        {
            var diferenca = inicio - inicio.Date.AddHours(10).AddMinutes(12);
            return TimeSpan.FromTicks((long)Math.Floor(diferenca.Ticks / (double)meiaHora.Ticks) * meiaHora.Ticks);
        }
    }

    /// <summary>O "dia D às hh:mm" do mockup, já deslocado (hora LOCAL, como a agenda grava).</summary>
    public static DateTime Em(int dias, int hora, int minuto) => inicio.Date.AddDays(dias).AddHours(hora).AddMinutes(minuto) + Deslocamento;

    /// <summary>O mesmo instante, como o CRM carimba (UTC).</summary>
    public static DateTimeOffset EmUtc(int dias, int hora, int minuto, int segundo = 0)
        => new DateTimeOffset(Em(dias, hora, minuto).AddSeconds(segundo)).ToUniversalTime();

    // As frases que citam horários são MONTADAS com eles: o texto escrito à mão diria "14:00"
    // enquanto a agenda, deslocada, marca 14:30.
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static string Hora(DateTime d) => d.ToString("HH:mm", PtBr);

    /// <summary>"14h" ou "14h30" — como o paciente escreve.</summary>
    public static string HoraFalada(DateTime d) => d.Minute == 0 ? $"{d.Hour}h" : $"{d.Hour}h{d.Minute:00}";

    public static string DiaDaSemana(DateTime d) => d.DayOfWeek switch
    {
        DayOfWeek.Monday => "segunda", DayOfWeek.Tuesday => "terça", DayOfWeek.Wednesday => "quarta",
        DayOfWeek.Thursday => "quinta", DayOfWeek.Friday => "sexta", DayOfWeek.Saturday => "sábado", _ => "domingo"
    };

    /// <summary>"terça 28/10 às 14:00".</summary>
    public static string Quando(DateTime d) => $"{DiaDaSemana(d)} {d.ToString("dd/MM", PtBr)} às {Hora(d)}";

    /// <summary>O texto em GSM-7, como o CRM manda o SMS (sem acento).</summary>
    public static string SemAcento(string texto)
        => new string(texto.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).Normalize(NormalizationForm.FormC);
}

/// <summary>
/// O CRM DE MENTIRA (out/2026, PR 3 do WhatsApp nativo — docs/whatsapp-nativo-implementacao.md):
/// um <see cref="IClienteDoCrm"/> em memória com as conversas do mockup aprovado, para a prévia
/// fotografar a tela e o <c>TelasBlazorAbremTests</c> clicar cada botão SEM um CRM de verdade.
/// O <see cref="ClienteDoCrmHttp"/> nunca é chamado na prévia nem em teste (<see cref="Registrar"/>).
///
/// O que ele imita do CRM (semdor-crm: <c>Store.cs</c>, <c>ServiceWorkflow.cs</c>,
/// <c>ReceptionHandoffs.cs</c>, <c>PatientIdentity.cs</c>, <c>ListaDesde.cs</c>), com as MESMAS frases:
/// <list type="bullet">
/// <item>toda escrita confere a <c>Version</c> (velha = <see cref="RecusaDoCrm"/> 409 "A conversa
/// mudou…"), incrementa a <c>Version</c> e carimba <c>UpdatedAt</c>;</item>
/// <item>o <c>Id</c> do envio e da nota é Guid "D" (o "N" é 400) e torna o envio idempotente;</item>
/// <item>escrever é assumir (sem dono assume; encerrada reabre; de outra pessoa é 409); nota,
/// transferir e encerrar pedem a conversa com quem escreve; devolver à fila pede o motivo;</item>
/// <item>a janela de 24 h: texto livre fora dela é 409 (o modelo passa); SMS só texto, sem acento;</item>
/// <item>o <c>?desde=</c> devolve o que mudou com 5 s de margem e o <c>Now</c> lido ANTES;</item>
/// <item>"não lidas" por pessoa (<c>/read</c> só sobe, e não carimba <c>UpdatedAt</c>).</item>
/// </list>
///
/// ⚠️ Duas diferenças de propósito:
/// <list type="bullet">
/// <item><b>O envio anda nas LEITURAS</b>: a resposta nasce <c>sending</c> e cada leitura seguinte
/// (lista, desde, abrir) a leva um passo — <c>accepted</c> → <c>delivered</c> → <c>seen</c>, com
/// <c>Version</c> nova como o recibo do provedor faz lá. Sem timer: a foto do "Enviando" é
/// possível e o teste não depende do relógio. No CRM real a resposta do <c>/reply</c> já volta
/// <c>accepted</c>; por isso aqui escrita nenhuma recusa "Aguarde o envio em andamento".</item>
/// <item><b>Todo mundo é a "ana"</b> (Ana Lima, supervisora no CRM): o falso não conhece o mapa
/// usuário do app → agente do CRM. É a recepcionista que entra na prévia.</item>
/// </list>
///
/// <b>Os <c>PatientId</c></b>: as fichas são criadas pela semente
/// (<c>Sementes/ConversasDoWhatsApp.cs</c>) num SQLite cujos ids são gerados, e o banco da prévia
/// e o de cada classe de teste são bancos diferentes. Por isso o falso não guarda número de
/// ficha: na PRIMEIRA chamada ele abre um escopo (<see cref="IServiceScopeFactory"/>), procura
/// cada ficha das conversas conferidas pelo NOME e confere o TELEFONE
/// (<see cref="ConversasNaTela.MesmoTelefone"/>) — os dois vêm de <see cref="PessoasDoWhatsApp"/>,
/// a mesma fonte da semente. Ficha não achada (banco sem a semente) deixa a conversa sem ficha,
/// nunca com o id de outra pessoa. Escolhido em vez de a semente gravar os ids num estático:
/// o estático é do processo, e a suíte semeia vários bancos em paralelo.
///
/// <b>As falhas</b>, para a foto dos estados: a variável de ambiente <see cref="VariavelDoModo"/>
/// = <c>fora-do-ar</c> (toda chamada dá <see cref="CrmIndisponivel"/>) ou <c>nao-configurado</c>
/// (<see cref="IClienteDoCrm.ConfiguradoAsync"/> falso e o resto <see cref="CrmNaoConfigurado"/>);
/// nos testes, a propriedade <see cref="Modo"/>. Sem a variável, o "configurado" é o de verdade:
/// o endereço do CRM nas Configurações (apagá-lo na tela de Configurações mostra o "ainda não foi ligado").
///
/// <b>O @SemDor</b> (24/10): responde a sugestão, a revisão e o resumo com textos fixos plausíveis (como o
/// <c>SemDorSecretariaDemo</c> do CRM) e põe etiquetas nas linhas de quem espera a clínica — uma delas de atenção
/// (a Lúcia). <see cref="VariavelDoModo"/> = <c>semdor-desligado</c> (a IA desligada: sem botão nem etiqueta) ou
/// <c>semdor-falhando</c> (ligada, sem responder: a frase do 502); nos testes, a propriedade <see cref="SemDor"/>.
///
/// <b>A auditoria do atendimento</b> (26/10, o app do Gerente): o painel das três secretárias (Ana, Bruna e Carla — os
/// números de outros dias são fixos; as avaliações e o "esperando agora" vêm da memória), a fila com três rascunhos do
/// @SemDor e duas conversas já avaliadas (<see cref="SemearAuditoria"/>), o detalhe com os critérios e os achados do
/// <c>QualityAudit.cs</c> do CRM e o salvar com as regras e as frases dele (impressão, versão, os cinco critérios). A
/// propriedade <see cref="DaGestao"/> falsa faz as quatro rotas darem o 403 de quem não é supervisora.
/// </summary>
public sealed class CrmDeMentira : IClienteDoCrm
{
    /// <summary>A variável de ambiente que simula a falha: <c>fora-do-ar</c> ou <c>nao-configurado</c>.</summary>
    public const string VariavelDoModo = "CLINICA_PREVIA_CRM";

    public enum ModoDoCrm { Normal, ForaDoAr, NaoConfigurado }

    /// <summary>Como o CRM responde agora (começa pela <see cref="VariavelDoModo"/>).</summary>
    public ModoDoCrm Modo { get; set; }

    public enum ModoDoSemDor { Ligado, Desligado, Falhando }

    /// <summary>Como o @SemDor responde agora (começa pela <see cref="VariavelDoModo"/>).</summary>
    public ModoDoSemDor SemDor { get; set; }

    /// <summary>O número oficial do WhatsApp da clínica (fictício) e o remetente do SMS.</summary>
    public const string RemetenteWhatsApp = "5522999990000";
    public const string RemetenteSms = "sms";

    /// <summary>Quem entra no CRM, seja qual for o usuário do app.</summary>
    public const string Eu = "ana";

    /// <summary>A margem do <c>?desde=</c> (a do <c>ListaDesde.Margem</c> do CRM).</summary>
    public static readonly TimeSpan MargemDoDesde = TimeSpan.FromSeconds(5);

    /// <summary>Os ids das conversas (Guid "D" fixos, como o CRM gera — fixos para o teste achá-las).</summary>
    public static class Ids
    {
        public const string Maria = "0f6a1e2b-0001-4c3d-9a10-000000000001";
        public const string NovoContato = "0f6a1e2b-0002-4c3d-9a10-000000000002";
        public const string Terezinha = "0f6a1e2b-0003-4c3d-9a10-000000000003";
        public const string Carlos = "0f6a1e2b-0004-4c3d-9a10-000000000004";
        public const string Joao = "0f6a1e2b-0005-4c3d-9a10-000000000005";
        public const string Roberto = "0f6a1e2b-0006-4c3d-9a10-000000000006";
        public const string Fernanda = "0f6a1e2b-0007-4c3d-9a10-000000000007";
        public const string Antonio = "0f6a1e2b-0008-4c3d-9a10-000000000008";
        public const string Alzira = "0f6a1e2b-0009-4c3d-9a10-000000000009";
        public const string Lucia = "0f6a1e2b-0010-4c3d-9a10-000000000010";
    }

    /// <summary>
    /// A leitura do @SemDor de cada conversa (o que o <c>SemDorTriagemWorker</c> do CRM teria guardado). Como no CRM,
    /// a linha só a mostra enquanto a última mensagem é do paciente e a conversa está aberta: quem responde a apaga.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, AppSemDorTag> Etiquetas = new Dictionary<string, AppSemDorTag>
    {
        [Ids.Maria] = new("remarcar", "Remarcar", false),
        [Ids.NovoContato] = new("valores", "Valores", false),
        [Ids.Terezinha] = new("confirmar", "Confirmou", false),
        [Ids.Alzira] = new("agendar", "Quer marcar", false),
        [Ids.Lucia] = new("urgencia", "Urgência clínica", true),
    };

    public const string SemDorDesligado = "O @SemDor está desligado neste CRM.";
    public const string SemDorSemResposta = "O @SemDor não respondeu agora. Escreva normalmente ou tente de novo em instantes.";

    private static readonly AppAgent[] Agentes =
    [
        new(Eu, "Ana Lima"), new("bruna", "Bruna Reis"), new("carla", "Carla Mendes"), new("paulo", "Paulo (Financeiro)")
    ];

    private static readonly string[] Filas = ["Recepção", "Agendamento", "Financeiro"];

    /// <summary>Os resultados de encerrar, com os rótulos de <c>Store.Outcomes</c> (ServiceWorkflow.cs).</summary>
    public static readonly IReadOnlyDictionary<string, string> Resultados = new Dictionary<string, string>
    {
        ["resolved"] = "Solicitação resolvida", ["scheduled"] = "Agendamento realizado",
        ["information"] = "Orientação prestada", ["followup"] = "Retorno necessário",
        ["no_response"] = "Sem retorno do paciente", ["duplicate"] = "Contato duplicado / engano"
    };

    /// <summary>O lembrete automático das 06:00 e o convite de retorno: os nomes REAIS aprovados na Meta em produção.</summary>
    public const string ModeloLembrete = "semdor_lembrete_sessao";
    public const string ModeloRecall = "semdor_recall";

    /// <summary>
    /// Os modelos aprovados. Primeiro os REAIS de produção (prefixo <c>semdor_</c>, a tabela KNOWN de
    /// <c>semdor-crm/src/Clinica.Crm/wwwroot/template-picker.js</c>: nome e quantidade de variáveis
    /// iguais; os textos são plausíveis, não os da Meta), depois os quatro do mockup e os dois de
    /// demonstração do CRM (<c>RichMessaging.cs</c>). Parameters = quantos <c>{{n}}</c> o texto tem.
    /// </summary>
    public static readonly AppTemplate[] Modelos =
    [
        new(ModeloRecall, "pt_BR", "APPROVED",
            "Olá, {{1}}! Aqui é a Clínica SemDor. Sentimos sua falta: quer que a gente veja um horário para você voltar ao tratamento? "
            + "Para não receber mais convites, responda PARAR.", 1, true, "", [], "MARKETING"),
        new("semdor_iniciar_atendimento", "pt_BR", "APPROVED",
            "Olá, {{1}}! Aqui é a recepção da Clínica SemDor, sobre {{2}}. Toque em \"Continuar atendimento\" para conversarmos por aqui.",
            2, true, "", ["Continuar atendimento"], "UTILITY"),
        new(ModeloLembrete, "pt_BR", "APPROVED",
            "Olá, {{1}}! Lembrando do seu horário na Clínica SemDor {{2}}. Confirme a presença ou escolha uma opção abaixo.",
            2, true, "", ["Confirmar", "Remarcar", "Cancelar"], "UTILITY"),
        new("semdor_horario_remarcado", "pt_BR", "APPROVED",
            "Olá, {{1}}! Seu horário na Clínica SemDor foi remarcado para {{2}}. Qualquer dúvida, é só responder por aqui.",
            2, true, "", [], "UTILITY"),
        new("semdor_agendamento_confirmado", "pt_BR", "APPROVED",
            "Olá, {{1}}! Seu horário na Clínica SemDor está marcado para {{2}}. Até lá!", 2, true, "", [], "UTILITY"),
        new("semdor_retorno_contato", "pt_BR", "APPROVED",
            "Olá, {{1}}! Aqui é a recepção da Clínica SemDor, retornando o seu contato. Como podemos ajudar?", 1, true, "", [], "UTILITY"),
        new("semdor_documento", "pt_BR", "APPROVED",
            "Olá, {{1}}! Segue o documento que você pediu à Clínica SemDor. Qualquer dúvida, é só responder por aqui.", 1, true, "", [], "UTILITY"),
        new(ModeloDoWhatsApp.LembreteSessao, "pt_BR", "APPROVED",
            "Olá, {{1}}! Lembrando que você tem {{2}} na Clínica SemDor {{3}}. Responda SIM para confirmar ou NÃO se precisar remarcar.",
            3, true, "", [], "UTILITY"),
        new(ModeloDoWhatsApp.RetornoTratamento, "pt_BR", "APPROVED",
            "Olá, {{1}}! Sentimos sua falta na {{2}}: já são {{3}} dias desde a última sessão. Quer que a gente veja um horário para você?",
            3, true, "", [], "UTILITY"),
        new(ModeloDoWhatsApp.DocumentoPronto, "pt_BR", "APPROVED",
            "Olá, {{1}}! O seu {{2}} está pronto. Pode retirar na recepção ou responder aqui que enviamos por mensagem.",
            2, true, "", [], "UTILITY"),
        new(ModeloDoWhatsApp.PrimeiroContato, "pt_BR", "APPROVED",
            "Olá, {{1}}! Aqui é a recepção da Clínica SemDor. Você pediu contato sobre {{2}}. Pode falar por aqui?",
            2, true, "", [], "UTILITY"),
        new("recall_semdor", "pt_BR", "APPROVED",
            "Olá, {{1}}! Aqui é da Clínica SemDor. Quer conversar sobre um novo agendamento? Para suspender os convites, responda PARAR.",
            1, true, "", [], "MARKETING"),
        new("semdor_confirmacao_24h", "pt_BR", "APPROVED",
            "Olá, {{1}}! Sua consulta na Clínica SemDor está agendada para {{2}}. Confirme sua presença ou escolha uma das opções abaixo.",
            2, true, "", ["Confirmar", "Remarcar", "Cancelar"], "UTILITY"),
    ];

    /// <summary>As respostas rápidas (as do mockup, assinadas pela Ana da prévia).</summary>
    public static readonly AppQuickReply[] RespostasRapidas =
    [
        new("qr-bom-dia", "Bom dia", "Bom dia! Aqui é a Ana, da Clínica SemDor. Em que posso ajudar?"),
        new("qr-endereco", "Endereço", "Estamos na Av. Atlântica, 1.200, sala 304, Macaé. Tem estacionamento no prédio."),
        new("qr-valor-acupuntura", "Valor da acupuntura",
            "A sessão avulsa de acupuntura é R$ 180,00 e o pacote de 10 sessões sai R$ 1.500,00. Atendemos Unimed e Bradesco Saúde."),
        new("qr-primeira-consulta", "Documentos da 1ª consulta",
            "Para a primeira consulta, traga documento com foto, carteirinha do convênio e os exames recentes, se tiver."),
        new("qr-horario", "Horário de atendimento", "Atendemos de segunda a sexta, das 8h às 18h, e aos sábados das 8h às 12h."),
    ];

    /// <summary>O teto de anexo do CRM (MediaStore.Limit).</summary>
    public const int TetoDoAnexo = ClienteDoCrmHttp.TetoDoAnexo;

    private static readonly TimeSpan ValidadeDoEndereco = TimeSpan.FromSeconds(30);

    private readonly IServiceScopeFactory? escopos;
    private readonly object trava = new();
    private readonly List<Conversa> conversas;
    private readonly Dictionary<(int Usuario, string Conversa), int> lidas = new();
    private readonly Dictionary<string, Anexo> anexos = new();
    private readonly HashSet<string> emVoo = new();
    private readonly SemaphoreSlim leituraDoBanco = new(1, 1);
    private readonly List<EntradaDaFila> entradasDaFila;
    private readonly List<Avaliacao> avaliacoes;
    private bool fichasProcuradas;
    private (bool Configurado, DateTimeOffset LidoEm)? endereco;

    /// <param name="escopos">Para achar as fichas e ler o endereço do CRM; nulo = sem banco (conversas sem ficha, sempre configurado).</param>
    public CrmDeMentira(IServiceScopeFactory? escopos)
    {
        this.escopos = escopos;
        Modo = (Environment.GetEnvironmentVariable(VariavelDoModo) ?? "").Trim().ToLowerInvariant() switch
        {
            "fora-do-ar" or "fora" => ModoDoCrm.ForaDoAr,
            "nao-configurado" or "sem-configuracao" => ModoDoCrm.NaoConfigurado,
            _ => ModoDoCrm.Normal
        };
        SemDor = (Environment.GetEnvironmentVariable(VariavelDoModo) ?? "").Trim().ToLowerInvariant() switch
        {
            "semdor-desligado" => ModoDoSemDor.Desligado,
            "semdor-falhando" => ModoDoSemDor.Falhando,
            _ => ModoDoSemDor.Ligado
        };
        conversas = Semear();
        (entradasDaFila, avaliacoes) = SemearAuditoria();
        // Os anexos que a semente já "enviou" (o PDF das orientações): servidos como os que a tela sobe.
        foreach (var a in conversas.SelectMany(c => c.AnexosDaSemente)) anexos[a.Id] = a;
    }

    /// <summary>Troca o <see cref="IClienteDoCrm"/> do <c>AddClinica</c> por este (prévia e <c>TelasBlazorAbremTests</c>).</summary>
    public static void Registrar(IServiceCollection servicos)
    {
        foreach (var d in servicos.Where(d => d.ServiceType == typeof(IClienteDoCrm)).ToList()) servicos.Remove(d);
        servicos.AddSingleton<IClienteDoCrm>(sp => new CrmDeMentira(sp.GetRequiredService<IServiceScopeFactory>()));
    }

    // ==================================================================== leituras

    public async Task<bool> ConfiguradoAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Modo switch
        {
            ModoDoCrm.NaoConfigurado => false,
            ModoDoCrm.ForaDoAr => true,
            _ => await EnderecoConfiguradoAsync(forcar: true, ct)
        };
    }

    public async Task<AppSession> SessaoAsync(int usuarioId, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        return new AppSession(Eu, "csrf-previa", Agentes, [new AppInbox(RemetenteWhatsApp, "WhatsApp da clínica")], Filas,
            AttachmentsEnabled: true, SendEnabled: true, WhatsappOff: false, Sms: new AppSms(true, "generic"), RecordingEnabled: true);
    }

    public async Task<AppConversationSummary[]> ListarConversasAsync(int usuarioId, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            AvancarEnvios(null);
            return conversas.OrderByDescending(c => c.UltimaAtividade).Select(c => Linha(c, usuarioId)).ToArray();
        }
    }

    public async Task<AppConversationsSince> ListarDesdeAsync(int usuarioId, DateTimeOffset desde, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            AvancarEnvios(null);
            // Como o CRM: o "agora" é lido ANTES de filtrar — o que mudar depois volta na próxima.
            var agora = DateTimeOffset.UtcNow;
            var mudaram = conversas.Where(c => c.UpdatedAt > desde - MargemDoDesde).OrderByDescending(c => c.UltimaAtividade).ToList();
            return new AppConversationsSince(mudaram.Select(c => Linha(c, usuarioId)).ToArray(),
                mudaram.Where(c => c.Closed).Select(c => c.Id).ToArray(), agora);
        }
    }

    public async Task<AppConversation> AbrirConversaAsync(int usuarioId, string conversaId, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            var c = Achar(conversaId);
            AvancarEnvios(c);
            return Foto(c);
        }
    }

    public async Task<AppTemplate[]> ModelosAsync(int usuarioId, string remetente, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        if (remetente == RemetenteSms) return [];
        if (remetente != RemetenteWhatsApp) throw new RecusaDoCrm("Número não configurado.", 400);
        return Modelos.ToArray();
    }

    public async Task<AppWorkspace> AreaDeTrabalhoAsync(int usuarioId, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        return new AppWorkspace(RespostasRapidas.ToArray(), new Dictionary<string, string>(Resultados));
    }

    public void EsquecerSessao(int usuarioId) { }

    // ---------- "Cara de WhatsApp", F2a (§15 do CRM): com as regras e as frases do RecursosDaConversa.cs ----------

    /// <summary>As etiquetas da clínica: as quatro de partida do CRM (ids fixos).</summary>
    public List<AppLabel> EtiquetasDaClinica { get; } =
        [new("agendar", "Agendar", false, 0), new("convenio", "Convênio", false, 0), new("retorno", "Retorno", false, 0), new("novo-paciente", "Novo paciente", false, 0)];

    /// <summary>Quem "está escrevendo" em cada conversa (a prévia mostra a Bruna escrevendo na conversa da Maria).</summary>
    public Dictionary<string, string[]> EscrevendoNaPrevia { get; } = new() { [Ids.Maria] = ["bruna"] };

    private readonly List<string> fixadas = new();

    // ---------- F2b (§16): endereço, contatos e serviços fictícios, como a gestão os teria configurado ----------

    /// <summary>O que o clipe oferece na prévia (dados fictícios).</summary>
    public AppShareOptions Clipe { get; set; } = new(
        new AppLocation("Clínica SemDor (fictícia)", "Rua do Exemplo, 100 — Centro", -22.9, -42.0),
        [new AppContactCard("8b1e2c3d-0001-4a00-9a00-000000000001", "Dra. Helena Fictícia", "5522999990101", "Acupuntura", false, 1),
         new AppContactCard("8b1e2c3d-0002-4a00-9a00-000000000002", "Dr. Rafael Exemplo", "5522999990102", "Clínico geral", false, 1)],
        [new AppService("8b1e2c3d-0101-4a00-9a00-000000000101", "Acupuntura", "Sessões com hora marcada, para dor crônica e ansiedade.", null, false, 1),
         new AppService("8b1e2c3d-0102-4a00-9a00-000000000102", "Avaliação inicial", "Uma conversa com o profissional para montar o plano.", null, false, 1)]);

    public async Task<AppShareOptions> OpcoesDoClipeAsync(int usuarioId, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava) return Clipe;
    }

    private AppShareOptions MudarClipe(Func<AppShareOptions, AppShareOptions> mudar)
    {
        if (!DaGestao) throw new RecusaDoCrm("Esta função está disponível para supervisores e administradores.", 403);
        return Clipe = mudar(Clipe);
    }

    public async Task<AppShareOptions> SalvarEnderecoAsync(int usuarioId, AppLocation endereco, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava) return MudarClipe(o => o with { Location = endereco });
    }

    public async Task<AppShareOptions> SalvarContatoAsync(int usuarioId, AppContactCard contato, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava) return MudarClipe(o =>
        {
            var novo = contato with { Id = string.IsNullOrEmpty(contato.Id) ? Guid.NewGuid().ToString("D") : contato.Id, Version = contato.Version + 1 };
            return o with { Contacts = o.Contacts.Where(x => x.Id != novo.Id).Append(novo).ToArray() };
        });
    }

    public async Task<AppShareOptions> SalvarServicoAsync(int usuarioId, AppService servico, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            if (System.Text.RegularExpressions.Regex.IsMatch(servico.Title + " " + servico.Text, @"R\$\s*\d"))
                throw new RecusaDoCrm("O cartão de serviço não leva preço. Tire o valor do texto.", 400);
            return MudarClipe(o =>
            {
                var novo = servico with { Id = string.IsNullOrEmpty(servico.Id) ? Guid.NewGuid().ToString("D") : servico.Id, Version = servico.Version + 1 };
                return o with { Services = o.Services.Where(x => x.Id != novo.Id).Append(novo).ToArray() };
            });
        }
    }

    public async Task<AppShareOptions> ImagemDoServicoAsync(int usuarioId, string servicoId, Stream? arquivo, string nome = "", string mime = "", CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava) return MudarClipe(o => o with { Services = o.Services.Select(s => s.Id == servicoId ? s with { ImageId = arquivo is null ? null : Guid.NewGuid().ToString("N") } : s).ToArray() });
    }

    public async Task<ArquivoDaMidia> VerImagemDoServicoAsync(int usuarioId, string servicoId, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        throw new RecusaDoCrm("Serviço sem imagem.", 404);
    }

    public async Task<AppConversation> CompartilharAsync(int usuarioId, string conversaId, AppShare envio, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            var c = Achar(conversaId);
            if (c.Messages.Any(m => m.Id == envio.Id)) return Foto(c);
            if (c.Sender == RemetenteSms) throw new RecusaDoCrm("Endereço, contato e serviço só vão pelo WhatsApp.", 400);
            if (DateTimeOffset.UtcNow - c.LastIncoming >= ConversasNaTela.DuracaoDaJanela)
                throw new RecusaDoCrm("A janela de 24 horas terminou. Use um modelo aprovado do WhatsApp ou continue por SMS.", 409);
            var agora = DateTimeOffset.UtcNow;
            AppMessage mensagem = envio.Kind switch
            {
                "location" => Clipe.Location is { } l
                    ? new AppMessage(envio.Id, "out", "📍 " + l.Name + " — " + l.Address, "LOCATION", Eu, agora, "accepted", Location: l)
                    : throw new RecusaDoCrm("O endereço da clínica ainda não foi configurado (Configurações).", 409),
                "contact" => Clipe.Contacts.FirstOrDefault(k => k.Id == envio.ItemId && !k.Archived) is { } k
                    ? new AppMessage(envio.Id, "out", "👤 " + k.Name + " — " + k.Role, "CONTACTS", Eu, agora, "accepted", SharedContact: new AppSharedContact(k.Name, k.Phone, k.Role))
                    : throw new RecusaDoCrm("Contato não encontrado.", 404),
                "service" => Clipe.Services.FirstOrDefault(s => s.Id == envio.ItemId && !s.Archived) is { } s
                    ? new AppMessage(envio.Id, "out", "*" + s.Title + "*\n" + s.Text, "TEXT", Eu, agora, "accepted")
                    : throw new RecusaDoCrm("Serviço não encontrado.", 404),
                _ => throw new RecusaDoCrm("Escolha endereço, contato ou serviço.", 400),
            };
            c.Messages.Add(mensagem);
            c.Version++; c.UpdatedAt = agora;
            return Foto(c);
        }
    }

    public async Task<AppConversation> AgendarAsync(int usuarioId, string conversaId, AppSchedule agendamento, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            var c = Achar(conversaId);
            if (c.Agendadas.Any(a => a.Id == agendamento.Id)) return Foto(c);
            var agora = DateTimeOffset.UtcNow;
            if (agendamento.At - agora < TimeSpan.FromMinutes(1) || agendamento.At - agora > TimeSpan.FromDays(30))
                throw new RecusaDoCrm("Escolha um horário de 1 minuto a 30 dias à frente.", 400);
            if (agendamento.Template is null && c.Sender != RemetenteSms && agendamento.At >= c.LastIncoming + ConversasNaTela.DuracaoDaJanela)
                throw new RecusaDoCrm("Nesse horário a janela de 24 horas já terá fechado. Agende até " +
                    (c.LastIncoming + ConversasNaTela.DuracaoDaJanela).ToLocalTime().ToString("dd/MM 'às' HH:mm") + " ou use um modelo aprovado.", 409);
            c.Agendadas.Add(new AppScheduledMessage(agendamento.Id, Eu, agendamento.Text, agendamento.At, "agendada", agora, agendamento.AttachmentId, agendamento.Template));
            c.UpdatedAt = agora;
            return Foto(c);
        }
    }

    // ---------- F2c (§17): opções do @SemDor, transcrição (desligada, como em produção), tentar de novo e saudação ----------

    /// <summary>A saudação do menu na prévia.</summary>
    public AppGreeting Saudacao { get; set; } = new(true, "Olá! Bem-vindo(a) à Clínica SemDor (fictícia). Como podemos ajudar?", 1);

    /// <summary>Quantas vezes as pílulas do @SemDor foram pedidas (o teste confere que abrir a conversa não pede).</summary>
    public int PedidosDeOpcoes => Volatile.Read(ref _pedidosDeOpcoes);
    private int _pedidosDeOpcoes;

    public async Task<AppSemDorOptions> OpcoesDoSemDorAsync(int usuarioId, string conversaId, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        ConferirSemDor();
        Interlocked.Increment(ref _pedidosDeOpcoes);
        lock (trava)
        {
            var c = Achar(conversaId);
            if (c.Recebidas == 0) throw new RecusaDoCrm("O paciente ainda não escreveu nada para o @SemDor responder.", 409);
            var nome = PrimeiroNome(c.PatientName.Length > 0 ? c.PatientName : c.Name);
            return new AppSemDorOptions([
                $"Olá{(nome.Length > 0 ? ", " + nome : "")}! Vou verificar na agenda e já te retorno.",
                "Pode me dizer qual dia e período ficam melhores para você?",
                "Obrigada pela mensagem! Um momento, por favor.",
            ]);
        }
    }

    public async Task<AppConversation> TranscreverAsync(int usuarioId, string conversaId, string mensagemId, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        throw new RecusaDoCrm("A transcrição de áudio está desligada neste CRM.", 409);
    }

    public async Task<AppConversation> TentarDeNovoAsync(int usuarioId, string conversaId, string mensagemId, AppRetry pedido, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            var c = Achar(conversaId);
            if (c.Messages.Any(m => m.Id == pedido.Id && m.RetryOf == mensagemId)) return Foto(c);
            var original = c.Messages.FirstOrDefault(m => m.Id == mensagemId && m.Direction == "out") ?? throw new RecusaDoCrm("Mensagem não encontrada nesta conversa.", 404);
            if (original.Status is not ("failed" or "uncertain")) throw new RecusaDoCrm("Esta mensagem não falhou.", 409);
            if (original.Status == "uncertain" && DateTimeOffset.UtcNow - original.At < TimeSpan.FromMinutes(10))
                throw new RecusaDoCrm("Ainda não se sabe se esta mensagem saiu. Espere alguns minutos: se não aparecer como entregue, tente de novo.", 409);
            if (c.Messages.Any(m => m.RetryOf == mensagemId && m.Status != "failed")) throw new RecusaDoCrm("Esta mensagem já foi enviada de novo.", 409);
            var agora = DateTimeOffset.UtcNow;
            c.Messages.Add(original with { Id = pedido.Id, AgentId = Eu, At = agora, Status = "accepted", Error = null, RetryOf = mensagemId, Reactions = null, Starred = false });
            c.Version++; c.UpdatedAt = agora;
            return Foto(c);
        }
    }

    public async Task<AppGreeting> SaudacaoAsync(int usuarioId, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava) return Saudacao;
    }

    public async Task<AppGreeting> SalvarSaudacaoAsync(int usuarioId, AppGreeting saudacao, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            if (!DaGestao) throw new RecusaDoCrm("Esta função está disponível para supervisores e administradores.", 403);
            if (saudacao.Version != Saudacao.Version) throw new RecusaDoCrm("A saudação mudou. Atualize antes de salvar.", 409);
            if ((saudacao.Text ?? "").Trim().Length is < 5 or > 700) throw new RecusaDoCrm("Escreva a saudação com 5 a 700 caracteres.", 400);
            return Saudacao = new AppGreeting(saudacao.Enabled, saudacao.Text!.Trim(), Saudacao.Version + 1);
        }
    }

    public async Task<AppConversation> CancelarAgendamentoAsync(int usuarioId, string conversaId, string agendamentoId, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            var c = Achar(conversaId);
            var i = c.Agendadas.FindIndex(a => a.Id == agendamentoId);
            if (i < 0) throw new RecusaDoCrm("Agendamento não encontrado nesta conversa.", 404);
            if (c.Agendadas[i].State is "enviada" or "enviando") throw new RecusaDoCrm("Esta mensagem já foi enviada.", 409);
            c.Agendadas[i] = c.Agendadas[i] with { State = "cancelada" };
            c.UpdatedAt = DateTimeOffset.UtcNow;
            return Foto(c);
        }
    }

    public async Task<AppConversation> ReagirAsync(int usuarioId, string conversaId, AppReact reacao, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            var c = Achar(conversaId);
            var emoji = (reacao.Emoji ?? "").Trim();
            if (emoji.Length > 20 || emoji.Any(char.IsAsciiLetterOrDigit)) throw new RecusaDoCrm("Escolha um emoji para reagir.", 400);
            var i = c.Messages.FindIndex(m => m.Id == reacao.MessageId);
            if (i < 0) throw new RecusaDoCrm("Mensagem não encontrada nesta conversa.", 404);
            if (DateTimeOffset.UtcNow - c.LastIncoming >= TimeSpan.FromHours(24)) throw new RecusaDoCrm("A janela de 24 horas terminou: a reação não chega ao paciente.", 409);
            var m = c.Messages[i];
            var reacoes = (m.Reactions ?? []).Where(r => r.FromPatient).ToList();
            if (emoji.Length > 0) reacoes.Add(new AppReaction(emoji, Eu, false, DateTimeOffset.UtcNow));
            c.Messages[i] = m with { Reactions = reacoes.ToArray() };
            c.UpdatedAt = DateTimeOffset.UtcNow;
            return Foto(c);
        }
    }

    public async Task<AppLabel[]> EtiquetasAsync(int usuarioId, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava) return EtiquetasDaClinica.ToArray();
    }

    public async Task<AppLabel[]> SalvarEtiquetaAsync(int usuarioId, AppLabelSave etiqueta, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            if (!DaGestao) throw new RecusaDoCrm("Esta função está disponível para supervisores e administradores.", 403);
            var nome = (etiqueta.Name ?? "").Trim();
            if (nome.Length is 0 or > 30) throw new RecusaDoCrm("Nome da etiqueta: preencha até 30 caracteres.", 400);
            var i = EtiquetasDaClinica.FindIndex(e => e.Id == etiqueta.Id);
            if (i >= 0) EtiquetasDaClinica[i] = EtiquetasDaClinica[i] with { Name = nome, Archived = etiqueta.Archived, Version = EtiquetasDaClinica[i].Version + 1 };
            else EtiquetasDaClinica.Add(new AppLabel(Guid.NewGuid().ToString("D"), nome, etiqueta.Archived, 1));
            return EtiquetasDaClinica.ToArray();
        }
    }

    public async Task<AppConversation> EtiquetarConversaAsync(int usuarioId, string conversaId, AppConversationLabels etiquetas, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            var c = Achar(conversaId);
            var novas = (etiquetas.Labels ?? []).Distinct().ToList();
            if (novas.Count > 10) throw new RecusaDoCrm("Use até 10 etiquetas por conversa.", 400);
            if (novas.FirstOrDefault(x => !EtiquetasDaClinica.Any(e => e.Id == x && !e.Archived) && !c.Labels.Contains(x)) is { } estranha)
                throw new RecusaDoCrm($"Etiqueta desconhecida: {estranha}.", 400);
            c.Labels.Clear(); c.Labels.AddRange(novas);
            c.UpdatedAt = DateTimeOffset.UtcNow;
            return Foto(c);
        }
    }

    public async Task<AppConversation> EstrelarAsync(int usuarioId, string conversaId, string mensagemId, AppStar estrela, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            var c = Achar(conversaId);
            var i = c.Messages.FindIndex(m => m.Id == mensagemId);
            if (i < 0) throw new RecusaDoCrm("Mensagem não encontrada nesta conversa.", 404);
            c.Messages[i] = c.Messages[i] with { Starred = estrela.Starred };
            c.UpdatedAt = DateTimeOffset.UtcNow;
            return Foto(c);
        }
    }

    public async Task<AppPins> FixadasAsync(int usuarioId, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava) return new AppPins(fixadas.ToArray(), 3);
    }

    public async Task<AppPins> FixarAsync(int usuarioId, string conversaId, AppPin fixar, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            _ = Achar(conversaId);
            if (fixar.Pinned && !fixadas.Contains(conversaId))
            {
                if (fixadas.Count >= 3) throw new RecusaDoCrm("Você já fixou 3 conversas. Desafixe uma para fixar esta.", 409);
                fixadas.Add(conversaId);
            }
            else if (!fixar.Pinned) fixadas.Remove(conversaId);
            return new AppPins(fixadas.ToArray(), 3);
        }
    }

    public async Task<AppTyping> EscrevendoAsync(int usuarioId, string conversaId, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava) { _ = Achar(conversaId); return new AppTyping(EscrevendoNaPrevia.GetValueOrDefault(conversaId, [])); }
    }

    public async Task<AppTyping> QuemEscreveAsync(int usuarioId, string conversaId, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava) { _ = Achar(conversaId); return new AppTyping(EscrevendoNaPrevia.GetValueOrDefault(conversaId, [])); }
    }

    public async Task ParouDeEscreverAsync(int usuarioId, string conversaId, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava) _ = Achar(conversaId);
    }

    /// <summary>Os pulsos de presença que chegaram (25/10): o teste confere que o vigia pulsa e que para.</summary>
    public int Pulsos { get; private set; }

    /// <summary>Como o <c>ReceptionSessions.Touch</c> do CRM: conectado por 120 s.</summary>
    public async Task<AppPresence> PulsoDePresencaAsync(int usuarioId, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava) Pulsos++;
        return new AppPresence(true, 120);
    }

    /// <summary>
    /// O paciente escreve (25/10, para os testes da espera e do turno): a mensagem entra como recebida, a
    /// conversa encerrada reabre sem dono — como o CRM faz com a mensagem nova.
    /// </summary>
    public void ChegouDoPaciente(string conversaId, string texto, DateTimeOffset? quando = null)
    {
        lock (trava)
        {
            var c = Achar(conversaId);
            var at = quando ?? DateTimeOffset.UtcNow;
            if (c.Closed) c.Reaberta(at);
            c.Recebida(at, texto);
            Gravar(c, at);
        }
    }

    // ==================================================================== o @SemDor (as frases e os 409/502 do Program.cs do CRM)

    public async Task<AppSemDorState> EstadoDoSemDorAsync(int usuarioId, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        // A "ana" da prévia é supervisora: o motivo da falha vem inteiro (para quem não é da gestão, o CRM manda "Fale com a gestão.").
        return SemDor switch
        {
            ModoDoSemDor.Desligado => new AppSemDorState(false, false, null, null, ""),
            ModoDoSemDor.Falhando => new AppSemDorState(true, false, DateTimeOffset.UtcNow.AddHours(-2), DateTimeOffset.UtcNow.AddMinutes(-3),
                "a conta da Anthropic está sem crédito."),
            _ => new AppSemDorState(true, true, DateTimeOffset.UtcNow.AddMinutes(-1), null, ""),
        };
    }

    public async Task<AppSemDorSuggestion> SugerirComSemDorAsync(int usuarioId, string conversaId, AppSemDorRequest pedido, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        ConferirSemDor();
        var rascunho = pedido.Rascunho?.Trim();
        if (rascunho is { Length: > 4096 }) throw new RecusaDoCrm("O texto passou de 4.096 caracteres.", 400);
        lock (trava)
        {
            var c = Achar(conversaId);
            if (string.IsNullOrEmpty(rascunho))
            {
                if (c.Recebidas == 0) throw new RecusaDoCrm("O paciente ainda não escreveu nada para o @SemDor responder.", 409);
                var nome = PrimeiroNome(c.PatientName.Length > 0 ? c.PatientName : c.Name);
                return new AppSemDorSuggestion(c.Id == Ids.Maria
                    ? $"Combinado, {nome}! Vou ver esse horário na agenda com a Dra. Helena e já te confirmo por aqui, tudo bem?"
                    : $"Olá{(nome.Length > 0 ? ", " + nome : "")}! Obrigada pela mensagem. Vou verificar e já te retorno com as opções, tudo bem?", "sugestao");
            }
            return new AppSemDorSuggestion(Revisar(rascunho), "revisao");
        }
    }

    public async Task<AppSemDorSummary> ResumirComSemDorAsync(int usuarioId, string conversaId, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        ConferirSemDor();
        lock (trava)
        {
            var c = Achar(conversaId);
            if (c.Messages.Count == 0) throw new RecusaDoCrm("Ainda não há conversa para resumir.", 409);
            if (c.Id == Ids.Maria)
                return new AppSemDorSummary("Remarcar a sessão de hoje: surgiu um compromisso no trabalho. Prefere à tarde.",
                    "A Ana ofereceu dois horários com a Dra. Helena; a paciente escolheu o primeiro.",
                    "Remarcar na agenda e confirmar o novo horário com ela.");
            var ultima = c.Messages.LastOrDefault(m => m.Direction == "in")?.Text;
            return new AppSemDorSummary(string.IsNullOrWhiteSpace(ultima) ? "Ainda não escreveu." : ultima.Trim(),
                c.Messages.Any(m => m.Direction == "out") ? "A clínica já respondeu." : "Ninguém respondeu ainda.",
                "Responder ao paciente.");
        }
    }

    /// <summary>Desligado é 409 (RecusaDoCrm); sem resposta é o 502 do CRM, que o cliente HTTP entrega como CrmIndisponivel com a frase.</summary>
    private void ConferirSemDor()
    {
        switch (SemDor)
        {
            case ModoDoSemDor.Desligado: throw new RecusaDoCrm(SemDorDesligado, 409);
            case ModoDoSemDor.Falhando: throw new CrmIndisponivel(SemDorSemResposta);
        }
    }

    private static string PrimeiroNome(string nome)
    {
        var primeiro = nome.Trim().Split(' ')[0];
        return primeiro.Length >= 2 && primeiro.All(char.IsLetter) ? primeiro : "";
    }

    /// <summary>A "revisão" de mentira: abreviações por extenso, a primeira letra maiúscula e o ponto final. O sentido não muda.</summary>
    private static string Revisar(string texto)
    {
        var trocas = new (string De, string Para)[] { ("vc", "você"), ("pra", "para"), ("tb", "também"), ("tbm", "também"), ("hj", "hoje"),
            ("amanha", "amanhã"), ("obg", "obrigada"), ("q", "que"), ("blz", "beleza") };
        // "as 14h" é hora (crase); "as consultas" não é.
        texto = System.Text.RegularExpressions.Regex.Replace(texto, @"\bas (?=\d)", "às ");
        var palavras = texto.Split(' ').Select(p =>
        {
            var miolo = p.TrimEnd(',', '.', '?', '!');
            var troca = trocas.FirstOrDefault(t => t.De == miolo.ToLowerInvariant());
            return troca.Para is null ? p : troca.Para + p[miolo.Length..];
        });
        var r = string.Join(' ', palavras).Trim();
        r = char.ToUpper(r[0], CultureInfo.GetCultureInfo("pt-BR")) + r[1..];
        return r.EndsWith('.') || r.EndsWith('?') || r.EndsWith('!') ? r : r + ".";
    }

    // ==================================================================== a auditoria do atendimento (26/10: QualityAudit.cs do CRM)

    /// <summary>A frase do 403 do CRM (<c>WorkspaceStore.RequireManager</c>) para quem não é da gestão.</summary>
    public const string SoGestao = "Esta função está disponível para supervisores e administradores.";

    /// <summary>O revisor do rascunho noturno: o @SemDor (o <c>ReviewerId</c> do contrato).</summary>
    public const string RevisorSemDor = "semdor";

    /// <summary>A pessoa é da gestão no CRM? A "ana" da prévia é supervisora; falso = as quatro rotas da auditoria dão 403.</summary>
    public bool DaGestao { get; set; } = true;

    /// <summary>Os cinco critérios, com os ids, os títulos e as perguntas do <c>QualityAudit.Criteria</c> do CRM.</summary>
    public static readonly AppQualityCriterion[] Criterios =
    [
        new("courtesy", "Cordialidade e respeito", "A comunicação foi respeitosa, acolhedora e adequada ao contexto? Avalie as palavras utilizadas; não presuma emoções ou intenções."),
        new("understanding", "Entendimento da necessidade", "A atendente identificou o pedido e esclareceu informações necessárias, sem ignorar dúvidas do paciente?"),
        new("clarity", "Clareza da orientação", "A resposta foi compreensível, específica e coerente com a pergunta? Não avalie a correção de uma conduta médica por este formulário."),
        new("resolution", "Encaminhamento e resolução", "O pedido foi resolvido ou encaminhado com responsável e próximo passo claros? Encerrar a conversa não comprova resolução."),
        new("followup", "Confirmação e continuidade", "Quando necessário, houve confirmação do entendimento, combinação do retorno e verificação de dúvidas restantes?"),
    ];

    /// <summary>Uma versão guardada, com a impressão da conversa no momento em que foi salva (o <c>Stale</c> da fila).</summary>
    private sealed record Avaliacao(string ConversaId, AppQualityReview Review, string Impressao);

    /// <summary>Uma linha da fila: a conversa, a secretária avaliada e por que entrou.</summary>
    private sealed record EntradaDaFila(string ConversaId, string AtendenteId, string Motivo);

    private sealed record Periodo(int Conversas, double? Mediana, int NoPrazo, int Medidas, int Resolvidas, int SemRetorno, int Transferencias);

    /// <summary>Os números de uma secretária que o falso não tem como medir (conversas de outros dias): fixos e plausíveis.
    /// O histórico entra só nos 30 dias; as avaliações e o "esperando agora" vêm do que está em memória.</summary>
    private sealed record NumerosDoPainel(string Id, Periodo Semana, Periodo Mes, int AvaliadasAntes, decimal MediaAntes);

    private static readonly NumerosDoPainel[] Painel =
    [
        new(Eu, new(14, 6.5, 11, 13, 6, 1, 1), new(58, 7.0, 44, 52, 27, 4, 3), 3, 84m),
        new("bruna", new(12, 12.0, 7, 11, 5, 2, 3), new(49, 10.5, 33, 45, 22, 6, 9), 4, 78m),
        new("carla", new(9, 9.5, 6, 8, 4, 0, 0), new(37, 8.0, 28, 34, 18, 2, 1), 2, 90m),
    ];

    public async Task<AppQualityPanel> PainelDaAuditoriaAsync(int usuarioId, int dias, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        ConferirGestao();
        if (dias is not (7 or 30)) throw new RecusaDoCrm("Escolha o período de 7 ou 30 dias.", 400);
        lock (trava)
        {
            var ate = DateTimeOffset.UtcNow;
            var de = ate.AddDays(-dias);
            var itens = Fila();
            var linhas = Painel.Select(n =>
            {
                var p = dias == 7 ? n.Semana : n.Mes;
                // A avaliação que vale é a final mais nova de cada conversa: avaliar de novo não conta duas vezes.
                var notas = avaliacoes.Where(a => a.Review.SubjectId == n.Id && a.Review.State == "final")
                    .GroupBy(a => a.ConversaId).Select(g => g.MaxBy(a => a.Review.Version)!.Review)
                    .Where(r => r.ReviewedAt >= de && r.Score is not null).Select(r => r.Score!.Value).ToList();
                var quantas = notas.Count + (dias == 30 ? n.AvaliadasAntes : 0);
                var soma = notas.Sum() + (dias == 30 ? n.AvaliadasAntes * n.MediaAntes : 0m);
                var esperando = conversas.Count(c => !c.Closed && c.AgentId == n.Id && c.Messages.LastOrDefault()?.Direction == "in");
                return new AppQualityAgent(n.Id, Nome(n.Id), p.Conversas, p.Mediana, p.NoPrazo, p.Medidas, esperando, p.Resolvidas, p.SemRetorno,
                    p.Transferencias, quantas, quantas == 0 ? null : Math.Round(soma / quantas, 1),
                    itens.Count(i => i.SubjectId == n.Id && i.State == "para-conferir"));
            }).ToArray();
            return new AppQualityPanel(de, ate, linhas, SemDor != ModoDoSemDor.Desligado);
        }
    }

    public async Task<AppQualityItem[]> FilaDaAuditoriaAsync(int usuarioId, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        ConferirGestao();
        lock (trava) return Fila();
    }

    public async Task<AppQualityDetail> DetalheDaAuditoriaAsync(int usuarioId, string conversaId, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        ConferirGestao();
        lock (trava)
        {
            var c = Achar(conversaId);
            AvancarEnvios(c);
            return new AppQualityDetail(Foto(c), Impressao(c), Criterios.ToArray(), Achados(c, DateTimeOffset.UtcNow).ToArray(), Participantes(c),
                avaliacoes.Where(a => a.ConversaId == c.Id).OrderByDescending(a => a.Review.ReviewedAt).ThenByDescending(a => a.Review.Version)
                    .Select(a => a.Review).ToArray());
        }
    }

    /// <summary>A falha que a evolução devolve no lugar dos números (nula = responde): o teste da seção derruba SÓ ela.</summary>
    public Exception? FalhaDaEvolucao { get; set; }

    /// <summary>
    /// A evolução semana a semana (GET /api/quality/evolucao): números FICTÍCIOS e fixos, um desenho por secretária — a Ana
    /// melhora a nota depois de uma devolutiva há cinco semanas, a Bruna é estável (com nota já na semana corrente), a Carla mantém a nota e piora o tempo da
    /// primeira resposta. Há semanas sem avaliação (nota nula: buraco no gráfico), e a semana corrente é parcial (poucas
    /// conversas). As avaliações feitas na prévia não entram aqui.
    /// </summary>
    public async Task<AppQualityTrend> EvolucaoDaAuditoriaAsync(int usuarioId, int semanas, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        ConferirGestao();
        if (FalhaDaEvolucao is { } falha) throw falha;
        if (semanas is < 4 or > 26) throw new RecusaDoCrm("Escolha de 4 a 26 semanas.", 400);
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var segunda = hoje.AddDays(-(((int)hoje.DayOfWeek + 6) % 7));
        var inicios = Enumerable.Range(0, semanas).Select(i => segunda.AddDays(-7 * (semanas - 1 - i))).ToArray();
        // k = semanas atrás (0 = a corrente). Cada linha: conversas, mediana da 1ª resposta, no prazo/medidas, nota e avaliações.
        AppQualityWeek Semana(DateOnly inicio, int k, string id)
        {
            var parcial = k == 0;
            (int conversas, double mediana, decimal? nota, int avaliacoes) = id switch
            {
                Eu => (parcial ? 4 : 13 + k % 3, 7.0 + (k % 2) * 0.5, k is 0 or 7 ? (decimal?)null : k >= 5 ? 66m + k % 3 * 2 : 82m + (4 - k) * 2, k >= 5 ? 1 : 2),
                "bruna" => (parcial ? 3 : 11 + k % 2, 11.0 + (k % 3) * 0.5, k is 3 or 9 ? (decimal?)null : 78m + (k % 2) * 2, 1),
                _ => (parcial ? 2 : 9, k >= 10 ? 6.0 : 14.5 - k * 0.9, k is 0 or 2 or 6 ? (decimal?)null : 88m + (k % 2) * 2, 1),
            };
            var medidas = conversas - 1;
            var noPrazo = (int)Math.Round(medidas * Math.Clamp(1.2 - mediana / 15.0, 0.2, 0.95));
            return new AppQualityWeek(inicio, conversas, Math.Round(mediana, 1), noPrazo, medidas, nota, nota is null ? 0 : (parcial ? 1 : avaliacoes));
        }
        return new AppQualityTrend(inicios, Painel.Select(n => new AppQualityTrendAgent(n.Id, Nome(n.Id),
            inicios.Select((d, i) => Semana(d, semanas - 1 - i, n.Id)).ToArray())).ToArray());
    }

    /// <summary>As regras e as frases do <c>QualityAudit.Save</c> do CRM; quem salva é a <see cref="Eu"/>.</summary>
    public async Task<AppQualityReview> SalvarAuditoriaAsync(int usuarioId, AppQualitySave avaliacao, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        ConferirGestao();
        lock (trava)
        {
            var c = Achar(avaliacao.ConversationId);
            if (avaliacao.Fingerprint != Impressao(c))
                throw new RecusaDoCrm("A conversa mudou durante a avaliação. Atualize a auditoria e confira as novas mensagens antes de salvar.", 409);
            if (!Participantes(c).Contains(avaliacao.SubjectId) || Agentes.All(a => a.Id != avaliacao.SubjectId))
                throw new RecusaDoCrm("Selecione uma atendente participante desta conversa.", 400);
            var versao = Versoes(c.Id, avaliacao.SubjectId).FirstOrDefault()?.Review.Version ?? 0;
            if (avaliacao.Version != versao) throw new RecusaDoCrm("Outra revisão foi salva. Atualize antes de continuar.", 409);
            if (avaliacao.State is not ("draft" or "final") || avaliacao.Outcome is not ("resolved" or "followup" or "inconclusive"))
                throw new RecusaDoCrm("Situação da revisão inválida.", 400);
            if (avaliacao.Answers is null || avaliacao.Answers.Length != Criterios.Length
                || avaliacao.Answers.Select(a => a.Criterion).Distinct().Count() != Criterios.Length)
                throw new RecusaDoCrm("Preencha os cinco critérios de auditoria.", 400);
            var final = avaliacao.State == "final";
            var respondeu = c.Messages.Any(m => Enviada(m) && m.AgentId == avaliacao.SubjectId);
            foreach (var r in avaliacao.Answers)
            {
                if (Criterios.All(k => k.Id != r.Criterion) || r.Score is < -1 or > 2 || r.Reason is null || r.Reason.Length > 2000
                    || r.MessageIds is null || r.MessageIds.Length > 30 || r.MessageIds.Any(id => c.Messages.All(m => m.Id != id)))
                    throw new RecusaDoCrm("Critério ou evidência inválidos.", 400);
                if (final && (r.Score is null || r.Reason.Trim().Length < 10 || r.Score >= 0 && r.MessageIds.Length == 0))
                    throw new RecusaDoCrm("Para concluir, avalie os cinco critérios e justifique cada um. Critérios avaliáveis exigem pelo menos uma mensagem como evidência.", 400);
                if (r.Score >= 0 && r.Criterion is "courtesy" or "clarity"
                    && (!respondeu || !r.MessageIds.Any(id => c.Messages.Any(m => m.Id == id && Enviada(m) && m.AgentId == avaliacao.SubjectId))))
                    throw new RecusaDoCrm("Cordialidade e clareza precisam de uma resposta confirmada da própria atendente como evidência. Caso contrário, use Não avaliável.", 400);
            }
            if (avaliacao.Feedback is null || avaliacao.Feedback.Length > 4000 || avaliacao.Action is null || avaliacao.Action.Length > 2000)
                throw new RecusaDoCrm("Limite de texto excedido.", 400);
            var agora = DateTimeOffset.UtcNow;
            var temAcao = avaliacao.Action.Trim().Length > 0;
            if (temAcao && (avaliacao.DueAt is not { } prazo || prazo.Year < 2020 || prazo > agora.AddYears(2)))
                throw new RecusaDoCrm("Defina um prazo válido para o plano de ação.", 400);
            if (avaliacao.ActionDone && !temAcao) throw new RecusaDoCrm("Informe a ação antes de marcá-la como concluída.", 400);
            if (final && avaliacao.Outcome == "followup" && !temAcao)
                throw new RecusaDoCrm("Registre o próximo passo e o prazo para um atendimento que precisa de retorno.", 400);

            var gravada = new AppQualityReview(avaliacao.SubjectId, versao + 1, avaliacao.State, Eu, agora, avaliacao.Answers.ToArray(),
                avaliacao.Outcome, avaliacao.Feedback, avaliacao.Action, temAcao ? avaliacao.DueAt : null, final ? Nota(avaliacao.Answers) : null);
            avaliacoes.Add(new(c.Id, gravada, Impressao(c)));
            if (!entradasDaFila.Any(e => e.ConversaId == c.Id && e.AtendenteId == avaliacao.SubjectId))
                entradasDaFila.Add(new(c.Id, avaliacao.SubjectId, "Escolhida pela gestão"));
            return gravada;
        }
    }

    private void ConferirGestao()
    {
        if (!DaGestao) throw new RecusaDoCrm(SoGestao, 403);
    }

    /// <summary>A fila: primeiro o que espera a gerente, depois o já avaliado; dentro de cada grupo, a conversa mais recente antes.</summary>
    private AppQualityItem[] Fila()
        => entradasDaFila.Select(e =>
        {
            var c = Achar(e.ConversaId);
            var versoes = Versoes(e.ConversaId, e.AtendenteId);
            var ultima = versoes.FirstOrDefault();
            var avaliada = ultima?.Review.State == "final";
            var rascunho = versoes.FirstOrDefault(v => v.Review.ReviewerId == RevisorSemDor)?.Review;
            return new AppQualityItem(c.Id, e.AtendenteId, Nome(e.AtendenteId), c.PatientName.Length > 0 ? c.PatientName : c.Name,
                c.UltimaAtividade, e.Motivo, avaliada ? "avaliada" : "para-conferir", rascunho is null ? null : Nota(rascunho.Answers),
                avaliada ? ultima!.Review.Score : null, ultima is not null && ultima.Impressao != Impressao(c));
        }).OrderBy(i => i.State == "avaliada").ThenByDescending(i => i.At).ToArray();

    /// <summary>As versões de uma secretária numa conversa, a mais nova primeiro.</summary>
    private List<Avaliacao> Versoes(string conversaId, string atendenteId)
        => avaliacoes.Where(a => a.ConversaId == conversaId && a.Review.SubjectId == atendenteId).OrderByDescending(a => a.Review.Version).ToList();

    /// <summary>A nota 0–100 do CRM: a média dos critérios avaliáveis (≥ 0) × 50, arredondada; nenhum avaliável = nula.</summary>
    private static decimal? Nota(AppQualityAnswer[] notas)
    {
        var validas = notas.Where(a => a.Score >= 0).Select(a => a.Score!.Value).ToArray();
        return validas.Length == 0 ? null : Math.Round((decimal)validas.Average() * 50m, 0);
    }

    /// <summary>Resposta da equipe que conta (o <c>ServiceMetrics.HumanSent</c> do CRM): saiu de uma pessoa e o provedor aceitou.</summary>
    private static bool Enviada(AppMessage m) => m.Direction == "out" && !string.IsNullOrWhiteSpace(m.AgentId) && m.AgentId != "automation"
        && m.Status is "accepted" or "delivered" or "seen" or "simulated";

    /// <summary>Quem da equipe participou: quem respondeu e o responsável atual (o <c>QualityAudit.Subjects</c>).</summary>
    private static string[] Participantes(Conversa c)
        => c.Messages.Where(Enviada).Select(m => m.AgentId).Append(c.AgentId).Where(a => !string.IsNullOrWhiteSpace(a)).Cast<string>().Distinct().ToArray();

    /// <summary>A impressão da conversa (o <c>QualityAudit.Fingerprint</c>): muda com mensagem nova, envio confirmado, dono, fila ou encerramento.</summary>
    private static string Impressao(Conversa c) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(
        System.Text.Json.JsonSerializer.Serialize(new
        {
            c.Closed, c.Queue, c.AgentId,
            messages = c.Messages.Select(m => new { m.Id, m.Direction, m.Text, m.Type, m.AgentId, m.At, m.AttachmentId, m.FileName, sent = Enviada(m) })
        })))).ToLowerInvariant();

    /// <summary>O que o sistema acha sem IA, com as frases do <c>QualityAudit.Findings</c> do CRM.</summary>
    private static List<AppQualityFinding> Achados(Conversa c, DateTimeOffset agora)
    {
        var achados = new List<AppQualityFinding>();
        var ordem = c.Messages.OrderBy(m => m.At).ToArray();
        var ultimaResposta = ordem.LastOrDefault(Enviada);
        var esperando = ordem.Where(m => m.Direction == "in" && (ultimaResposta is null || m.At > ultimaResposta.At)).ToArray();
        if (esperando.Length > 0)
        {
            var minutos = Math.Max(0, (int)(agora - esperando[0].At).TotalMinutes);
            achados.Add(new("awaiting", c.Closed || minutos >= 15 ? "attention" : "info",
                c.Closed ? "Encerrada com mensagem sem resposta posterior" : "Mensagem aguardando resposta",
                $"{minutos} min corridos desde a primeira mensagem pendente. Esse tempo inclui períodos fora do expediente e não é uma avaliação da atendente.",
                esperando.Select(m => m.Id).ToArray()));
        }
        var pedidos = ordem.Where(m => m.Direction == "in" && System.Text.RegularExpressions.Regex.IsMatch(m.Text,
            "não entendi|nao entendi|não resolveu|nao resolveu|não responderam|nao responderam|quero reclamar|preciso falar com",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)).TakeLast(5).ToArray();
        if (pedidos.Length > 0)
            achados.Add(new("clarification", "attention", "Pedido de esclarecimento ou reclamação a conferir",
                "Expressão localizada no texto do paciente. Leia as respostas seguintes antes de concluir se o problema permanece.", pedidos.Select(m => m.Id).ToArray()));
        var midias = ordem.Where(m => m.Type is "AUDIO" or "VIDEO" or "IMAGE" or "DOCUMENT").ToArray();
        if (midias.Length > 0)
            achados.Add(new("media", "info", "Há anexos para revisão humana",
                "Esta triagem não transcreve nem interpreta áudios, imagens, vídeos ou documentos. Abra o conteúdo antes de avaliar.", midias.Select(m => m.Id).ToArray()));
        var falhas = ordem.Where(m => m.Direction == "out" && m.AgentId != "automation" && m.Status is "failed" or "uncertain" or "sending").ToArray();
        if (falhas.Length > 0)
            achados.Add(new("delivery", "attention", "Envio com falha ou sem confirmação",
                "As mensagens indicadas não contam como resposta confirmada nesta triagem. Confira o status antes de atribuir uma falha de atendimento.",
                falhas.Select(m => m.Id).ToArray()));
        if (!ordem.Any(Enviada))
            achados.Add(new("no_reply", "info", "Sem resposta confirmada no histórico",
                "Pode ser um atendimento recente ou ainda não assumido. Não há base para avaliar a cordialidade de uma resposta inexistente.", []));
        return achados;
    }

    /// <summary>
    /// A fila e as versões da semente, sobre as conversas do mockup: três rascunhos do @SemDor para a gerente conferir
    /// (Maria/Ana, Lúcia/Bruna, Alzira/Bruna) e duas já avaliadas (Roberto/Ana, Antônio/Bruna — o rascunho e a final).
    /// As evidências são os ids das mensagens DESTA execução (as enviadas têm Guid novo a cada processo).
    /// </summary>
    private (List<EntradaDaFila> Fila, List<Avaliacao> Avaliacoes) SemearAuditoria()
    {
        DateTimeOffset T(int dias, int h, int m) => RelogioDaPrevia.EmUtc(dias, h, m);
        var fila = new List<EntradaDaFila>();
        var guardadas = new List<Avaliacao>();
        Conversa C(string id) => conversas.Single(c => c.Id == id);
        static string[] Dela(Conversa c, string agente) => c.Messages.Where(m => Enviada(m) && m.AgentId == agente).Select(m => m.Id).ToArray();
        static string[] DoPaciente(Conversa c) => c.Messages.Where(m => m.Direction == "in").Select(m => m.Id).ToArray();
        static AppQualityAnswer N(string criterio, int nota, string razao, params string[] provas) => new(criterio, nota, razao, provas);

        void Guardar(Conversa c, string atendente, string estado, string revisor, DateTimeOffset em, AppQualityAnswer[] notas, string resultado,
            string retorno, string acao = "", DateTimeOffset? prazo = null)
        {
            var versao = guardadas.Count(a => a.ConversaId == c.Id && a.Review.SubjectId == atendente) + 1;
            guardadas.Add(new(c.Id, new AppQualityReview(atendente, versao, estado, revisor, em, notas, resultado, retorno, acao,
                acao.Length == 0 ? null : prazo, estado == "final" ? Nota(notas) : null), Impressao(c)));
        }

        // ----- Maria / Ana: remarcação bem conduzida, mas o novo horário ainda não foi confirmado à paciente.
        var maria = C(Ids.Maria);
        var anaNaMaria = Dela(maria, Eu);
        var doPacienteMaria = DoPaciente(maria);
        fila.Add(new(maria.Id, Eu, "Sorteio da semana"));
        Guardar(maria, Eu, "draft", RevisorSemDor, T(0, 10, 11),
        [
            N("courtesy", 2, "Cumprimentou pelo nome e acolheu o pedido sem cobrança.", anaNaMaria),
            N("understanding", 2, "Entendeu que era remarcar e ofereceu horários à tarde, como a paciente prefere.", [doPacienteMaria[0], .. anaNaMaria]),
            N("clarity", 2, "Deu dois horários com dia, hora e profissional.", anaNaMaria),
            N("resolution", 1, "A paciente escolheu o horário, mas a remarcação ainda não foi confirmada a ela.", doPacienteMaria[^1]),
            N("followup", 1, "Falta confirmar o novo horário por escrito.", doPacienteMaria[^1]),
        ], "followup", "Boa condução; falta fechar a remarcação com a paciente.", "Confirmar à paciente o novo horário marcado na agenda.", T(0, 18, 0));

        // ----- Lúcia / Bruna: relato de reação ao tratamento sem resposta; a transferência à Ana ainda não foi aceita.
        var lucia = C(Ids.Lucia);
        var queixa = DoPaciente(lucia)[^1];
        fila.Add(new(lucia.Id, "bruna", "Espera longa"));
        Guardar(lucia, "bruna", "draft", RevisorSemDor, T(0, 10, 10),
        [
            N("courtesy", 2, "A mensagem depois da sessão foi cordial e deixou o canal aberto.", Dela(lucia, "bruna")),
            N("understanding", 0, "A paciente relatou inchaço e dor depois da sessão e ainda não teve resposta.", queixa),
            N("clarity", -1, "Não há resposta da atendente à pergunta para avaliar."),
            N("resolution", 1, "Pediu a transferência com o contexto, mas a paciente segue sem retorno.", queixa),
            N("followup", 0, "Ninguém avisou a paciente de que o caso está sendo visto.", queixa),
        ], "followup", "Relato de reação ao tratamento sem resposta: conferir a espera.", "Responder à paciente com a orientação da Dra. Helena ainda hoje.", T(0, 12, 0));

        // ----- Alzira / Bruna: respondeu ao convite de retorno ontem e ninguém respondeu.
        var alzira = C(Ids.Alzira);
        var resposta = DoPaciente(alzira)[^1];
        fila.Add(new(alzira.Id, "bruna", "Retorno sem resposta"));
        Guardar(alzira, "bruna", "draft", RevisorSemDor, T(0, 7, 0),
        [
            N("courtesy", 2, "O convite foi gentil e chamou a paciente pelo nome.", Dela(alzira, "bruna")),
            N("understanding", 1, "A paciente disse quando quer voltar; ninguém confirmou que a clínica vai procurá-la.", resposta),
            N("clarity", -1, "A única mensagem da atendente é o modelo do convite."),
            N("resolution", 1, "O retorno ficou em aberto: falta combinar quem procura a paciente e quando.", resposta),
            N("followup", 0, "Sem resposta à paciente desde ontem à tarde.", resposta),
        ], "followup", "A paciente quer voltar em duas semanas: registrar o retorno.", "Responder e marcar o contato de retorno para daqui a duas semanas.", T(13, 10, 0));

        // ----- Roberto / Ana: avaliada. O @SemDor sugeriu 100; a gerente tirou um ponto da continuidade (90).
        var roberto = C(Ids.Roberto);
        var anaNoRoberto = roberto.Messages.Where(m => Enviada(m) && m.AgentId == Eu).ToList();
        var oferta = anaNoRoberto.First(m => m.Type == "TEXT").Id;
        var orientacoes = anaNoRoberto.First(m => m.Type == "DOCUMENT").Id;
        var fechamento = anaNoRoberto.Last().Id;
        var doPacienteRoberto = DoPaciente(roberto);
        var serveSim = roberto.Messages.First(m => m.Direction == "in" && m.Text == "Serve sim").Id;
        AppQualityAnswer[] RobertoComum(int continuidade, string razao, params string[] provas) =>
        [
            N("courtesy", 2, "Cordial do início ao fim, sempre pelo nome.", oferta, fechamento),
            N("understanding", 2, "Considerou o pedido, a foto e o áudio antes de oferecer o horário da manhã.", doPacienteRoberto[0], oferta),
            N("clarity", 2, "Dia, hora e profissional na mesma mensagem, e as orientações em PDF.", oferta, orientacoes),
            N("resolution", 2, "Remarcou e o paciente confirmou.", serveSim),
            N("followup", continuidade, razao, provas),
        ];
        fila.Add(new(roberto.Id, Eu, "Sorteio da semana"));
        Guardar(roberto, Eu, "draft", RevisorSemDor, T(0, 7, 0), RobertoComum(2, "Fechou o combinado com o dia da sessão.", fechamento),
            "resolved", "Atendimento completo, sem pendência.");
        Guardar(roberto, Eu, "final", Eu, T(0, 9, 30), RobertoComum(1, "Não perguntou se as orientações ficaram claras.", orientacoes),
            "resolved", "Boa condução: ouviu tudo o que o paciente mandou e fechou o combinado. Na próxima, pergunte se as orientações ficaram claras.");

        // ----- Antônio / Bruna (SMS): avaliada com 100; o @SemDor tinha sugerido 90.
        var antonio = C(Ids.Antonio);
        var brunaNoAntonio = Dela(antonio, "bruna");
        var doPacienteAntonio = DoPaciente(antonio);
        AppQualityAnswer[] AntonioComum(int continuidade, string razao) =>
        [
            N("courtesy", 2, "Tratou o paciente com respeito, pelo nome.", brunaNoAntonio),
            N("understanding", 2, "Entendeu o pedido do bloqueio e marcou na hora.", doPacienteAntonio[0], brunaNoAntonio[0]),
            N("clarity", 2, "Dia, hora, profissional e a orientação de chegar 15 min antes.", brunaNoAntonio),
            N("resolution", 2, "Marcou o BSV e encerrou com o resultado certo.", brunaNoAntonio),
            N("followup", continuidade, razao, doPacienteAntonio[^1]),
        ];
        fila.Add(new(antonio.Id, "bruna", "Sorteio da semana"));
        Guardar(antonio, "bruna", "draft", RevisorSemDor, T(0, 7, 0), AntonioComum(1, "Encerrou logo depois da resposta do paciente."),
            "resolved", "Atendimento resolvido pelo SMS.");
        Guardar(antonio, "bruna", "final", Eu, T(0, 9, 40), AntonioComum(2, "O paciente confirmou que entendeu antes de encerrar."),
            "resolved", "Atendimento completo pelo SMS: marcou, orientou a chegar antes e o paciente confirmou.");

        return (fila, guardadas);
    }

    // ==================================================================== escritas

    public async Task<AppConversation> NovaConversaAsync(int usuarioId, AppNewConversation pedido, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        var digitos = new string((pedido.Contact ?? "").Where(char.IsAsciiDigit).ToArray());
        if (digitos.Length is 10 or 11) digitos = "55" + digitos;
        var remetenteConhecido = pedido.Sender is RemetenteWhatsApp or RemetenteSms;
        if (!remetenteConhecido || string.IsNullOrWhiteSpace(pedido.Name) || pedido.Name.Length > 120 || digitos.Length is < 10 or > 15)
            throw new RecusaDoCrm("Preencha nome, telefone com DDI e número de origem válido.", 400);
        if (pedido.Sender == RemetenteSms && !(digitos.Length == 13 && digitos[4] == '9'))
            throw new RecusaDoCrm("SMS só chega a celular. Confira o número (DDI, DDD e 9 dígitos).", 400);
        lock (trava)
        {
            var existente = conversas.FirstOrDefault(c => c.Sender == pedido.Sender && c.Contact == digitos);
            if (existente is not null) return Foto(existente);
            var c = new Conversa(Guid.NewGuid().ToString("D"), pedido.Name.Trim(), digitos, pedido.Sender) { AgentId = Eu };
            var agora = DateTimeOffset.UtcNow;
            c.Audit.Add(new(agora, Nome(Eu), pedido.Sender == RemetenteSms ? "Criou um atendimento por SMS."
                : "Criou um novo atendimento. Aguardando envio de modelo ou mensagem do contato."));
            Gravar(c, agora);
            conversas.Add(c);
            return Foto(c);
        }
    }

    /// <summary>
    /// O ENVIO NA HORA (dez/2026): o teste segura a resposta do POST (o balão tem de estar na tela ANTES dela) e pode fazer
    /// o próximo envio falhar como o CRM fora do ar. Nulo/falso = como sempre.
    /// </summary>
    public TaskCompletionSource? SegurarResposta { get; set; }
    public bool FalharProximaResposta { get; set; }

    /// <summary>
    /// Só na prévia aberta à mão (fotos do relógio): CLINICA_PREVIA_ENVIO_MS segura cada resposta como a espera da Meta
    /// (1,1 a 1,7 s em produção) e CLINICA_PREVIA_ENVIO_FALHA=1 faz o PRIMEIRO envio falhar (o Reenviar passa).
    /// </summary>
    private static readonly int AtrasoDoEnvio = int.TryParse(Environment.GetEnvironmentVariable("CLINICA_PREVIA_ENVIO_MS"), out var ms) ? ms : 0;
    private int _falhasDaPrevia = Environment.GetEnvironmentVariable("CLINICA_PREVIA_ENVIO_FALHA") == "1" ? 1 : 0;

    public async Task<AppConversation> ResponderAsync(int usuarioId, string conversaId, AppReply resposta, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        if (SegurarResposta is { } segura) await segura.Task.WaitAsync(ct);
        if (AtrasoDoEnvio > 0) await Task.Delay(AtrasoDoEnvio, ct);
        if (Interlocked.Exchange(ref _falhasDaPrevia, 0) == 1) throw new CrmIndisponivel("O CRM não respondeu (prévia).");
        if (FalharProximaResposta) { FalharProximaResposta = false; throw new CrmIndisponivel("O CRM não respondeu (teste)."); }
        lock (trava)
        {
            var c = Achar(conversaId);
            var texto = resposta.Text;
            if (!Guid.TryParseExact(resposta.Id, "D", out _) || texto is null || texto.Length > 4096
                || string.IsNullOrWhiteSpace(texto) && resposta.Template is null && resposta.AttachmentId is null)
                throw new RecusaDoCrm("Mensagem inválida (limite de 4.096 caracteres).", 400);
            var sms = c.Sender == RemetenteSms;
            if (sms && (resposta.Template is not null || resposta.AttachmentId is not null || resposta.ReplyToId is not null))
                throw new RecusaDoCrm("SMS envia somente texto: sem modelos, anexos, botões ou citações.", 400);

            var mensagem = Preparar(c, resposta, sms);
            // O mesmo Id de novo é a mesma resposta (a resposta HTTP se perdeu): devolve, não duplica.
            var anterior = c.Messages.FirstOrDefault(m => m.Direction == "out" && m.Id == resposta.Id);
            if (anterior is not null)
            {
                if (anterior.Text != mensagem.Text || anterior.AttachmentId != mensagem.AttachmentId || anterior.Template?.Name != mensagem.Template?.Name)
                    throw new RecusaDoCrm("Identificador de envio já utilizado.", 409);
                return Foto(c);
            }
            if (conversas.Any(o => o.Id != c.Id && o.Messages.Any(m => m.Id == resposta.Id)))
                throw new RecusaDoCrm("Identificador já utilizado em outra conversa.", 409);
            Conferir(c, resposta.Version);
            var agora = DateTimeOffset.UtcNow;
            // No CRM as recusas abaixo desfazem a transação; aqui elas vêm ANTES de mexer na conversa.
            if (!c.Closed && c.AgentId is not null && c.AgentId != Eu)
                throw new RecusaDoCrm($"Esta conversa está com {Nome(c.AgentId)}. Peça a transferência para escrever.", 409);
            if (resposta.Template is null && !sms && agora - c.LastIncoming >= ConversasNaTela.DuracaoDaJanela)
                throw new RecusaDoCrm("A janela de 24 horas terminou. Use um modelo aprovado do WhatsApp ou continue por SMS.", 409);
            AssumirAoEscrever(c, agora);
            c.Messages.Add(mensagem with { At = agora, AgentId = Eu, Status = "sending" });
            emVoo.Add(mensagem.Id);
            Gravar(c, agora);
            return Foto(c);
        }
    }

    public async Task<AppConversation> AnotarAsync(int usuarioId, string conversaId, AppNoteRequest nota, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            var c = Achar(conversaId);
            if (!Guid.TryParseExact(nota.Id, "D", out _) || string.IsNullOrWhiteSpace(nota.Text) || nota.Text.Length > 4000)
                throw new RecusaDoCrm("Preencha uma nota de até 4.000 caracteres.", 400);
            var anterior = c.Notes.FirstOrDefault(n => n.Id == nota.Id);
            if (anterior is not null)
            {
                if (anterior.AgentId != Eu || anterior.Text != nota.Text) throw new RecusaDoCrm("Identificador de nota já utilizado.", 409);
                return Foto(c);
            }
            Conferir(c, nota.Version);
            Dono(c);
            var agora = DateTimeOffset.UtcNow;
            c.Notes.Add(new(nota.Id, nota.Text, Eu, agora));
            c.Audit.Add(new(agora, Nome(Eu), "Adicionou uma nota interna"));
            Gravar(c, agora);
            return Foto(c);
        }
    }

    public async Task MarcarLidaAsync(int usuarioId, string conversaId, AppReadMarker marcador, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            var c = Achar(conversaId);
            if (marcador.IncomingCount < 0 || marcador.IncomingCount > c.Recebidas)
                throw new RecusaDoCrm("Contagem inválida.", 400);
            // Como o read_markers do CRM: só sobe (MAX) e não carimba UpdatedAt.
            lidas[(usuarioId, c.Id)] = Math.Max(Lidas(c, usuarioId), marcador.IncomingCount);
        }
    }

    public async Task MarcarNaoLidaAsync(int usuarioId, string conversaId, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            var c = Achar(conversaId);
            if (c.Recebidas == 0) throw new RecusaDoCrm("Não há mensagem recebida para marcar como não lida.", 400);
            // Como o /unread do CRM: a última recebida volta a contar, só para quem pediu.
            lidas[(usuarioId, c.Id)] = c.Recebidas - 1;
        }
    }

    public async Task<AppConversation> AssumirAsync(int usuarioId, string conversaId, AppChange mudanca, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            var c = Achar(conversaId);
            Conferir(c, mudanca.Version);
            if (c.Closed || c.AgentId is not null) throw new RecusaDoCrm("Esta conversa já tem responsável ou está encerrada.", 409);
            c.AgentId = Eu;
            var agora = DateTimeOffset.UtcNow;
            c.Audit.Add(new(agora, Nome(Eu), "Assumiu o atendimento humano; respostas automáticas suspensas"));
            Gravar(c, agora);
            return Foto(c);
        }
    }

    /// <summary>
    /// Como o CRM (<c>Store.RequestTransfer</c>): para uma PESSOA a conversa não muda de mãos — nasce o pedido, que
    /// passa quando ela aceitar; para a fila (o setor), passa na hora, sem responsável. Um pedido pendente por vez.
    /// </summary>
    public async Task<AppConversation> TransferirAsync(int usuarioId, string conversaId, AppChange mudanca, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            var c = Achar(conversaId);
            Conferir(c, mudanca.Version);
            Dono(c);
            if (mudanca.Queue is null || !Filas.Contains(mudanca.Queue)) throw new RecusaDoCrm("Escolha uma fila válida.", 400);
            if (mudanca.AgentId is not null && (mudanca.AgentId == Eu || Agentes.All(a => a.Id != mudanca.AgentId)))
                throw new RecusaDoCrm("Escolha outro atendente habilitado na fila de destino.", 400);
            if (c.Pedido is not null) throw new RecusaDoCrm("Já existe uma transferência aguardando aceite. Cancele antes de solicitar outra.", 409);
            var contexto = (mudanca.Note ?? "").Trim();
            if (contexto.Length > 2000) throw new RecusaDoCrm("Confira a fila e o contexto opcional de até 2.000 caracteres.", 400);
            var agora = DateTimeOffset.UtcNow;
            if (mudanca.AgentId is { } para)
            {
                c.Pedir(new AppPendingTransfer(Guid.NewGuid().ToString("D"), Eu, para, contexto, agora), mudanca.Queue);
                c.Audit.Add(new(agora, Nome(Eu), $"Solicitou transferência para {Nome(para)} / {mudanca.Queue}; aguardando aceite"));
            }
            else
            {
                if (contexto.Length > 0) c.Notes.Add(new(Guid.NewGuid().ToString("D"), "Encaminhamento à fila: " + contexto, Eu, agora));
                c.AgentId = null;
                c.Queue = mudanca.Queue;
                c.Audit.Add(new(agora, Nome(Eu), $"Encaminhou para a fila {c.Queue}, sem responsável"));
            }
            Gravar(c, agora);
            return Foto(c);
        }
    }

    /// <summary>
    /// Como o CRM (<c>Store.DecideTransfer</c>): aceitar e recusar são de quem recebe; cancelar, de quem pediu; recusar
    /// pede o motivo (3 a 500 letras); repetir a mesma decisão é inofensivo. Aqui todo mundo é a <see cref="Eu"/>: ela
    /// aceita o que pediram para ela e cancela o que ela pediu.
    /// </summary>
    public async Task<AppTransferDecided> DecidirTransferenciaAsync(int usuarioId, string pedidoId, string acao, AppTransferDecision decisao,
        CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            if (acao is not ("accept" or "reject" or "cancel")) throw new RecusaDoCrm("Ação inválida.", 400);
            var c = conversas.FirstOrDefault(x => x.Pedido?.Id == pedidoId || x.Decididos.ContainsKey(pedidoId))
                    ?? throw new RecusaDoCrm("Transferência não encontrada.", 404);
            if (c.Decididos.TryGetValue(pedidoId, out var ja))
                return ja == acao ? new AppTransferDecided(c.Id) : throw new RecusaDoCrm("Esta transferência não está mais pendente.", 409);
            var pedido = c.Pedido!;
            if (acao == "cancel" ? pedido.From != Eu : pedido.To != Eu) throw new RecusaDoCrm("Esta solicitação não pode ser alterada por você.", 403);
            var motivo = (decisao.Reason ?? "").Trim();
            if (motivo.Length > 500 || acao == "reject" && motivo.Length < 3) throw new RecusaDoCrm("Ao recusar, informe um motivo de 3 a 500 caracteres.", 400);
            var agora = DateTimeOffset.UtcNow;
            if (acao == "accept")
            {
                c.AgentId = Eu;
                c.Queue = c.FilaDoPedido;
                if (pedido.Note.Length > 0) c.Notes.Add(new(Guid.NewGuid().ToString("D"), "Transferência: " + pedido.Note, pedido.From, agora));
            }
            var verbo = acao == "accept" ? "Aceitou" : acao == "reject" ? "Recusou" : "Cancelou";
            c.Audit.Add(new(agora, Nome(Eu), verbo + " a transferência" + (motivo.Length > 0 ? ": " + motivo : "")));
            c.Decidir(acao);
            Gravar(c, agora);
            return new AppTransferDecided(c.Id);
        }
    }

    public async Task<AppConversation> ReabrirAsync(int usuarioId, string conversaId, AppChange mudanca, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            var c = Achar(conversaId);
            Conferir(c, mudanca.Version);
            if (!c.Closed) throw new RecusaDoCrm("Esta conversa já está aberta.", 409);
            c.Closed = false;
            c.ClosedAt = null;
            c.AgentId = Eu;
            var agora = DateTimeOffset.UtcNow;
            c.Audit.Add(new(agora, Nome(Eu), "Reabriu e assumiu o atendimento humano"));
            Gravar(c, agora);
            return Foto(c);
        }
    }

    public async Task<AppConversation> MarcarResolvidaAsync(int usuarioId, string conversaId, AppResolved marcacao, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            // A regra do CRM (SituacaoDaConversa.cs, semdor-crm #73): idempotente; Resolvido conclui; Não resolvido reabre.
            var c = Achar(conversaId);
            if (marcacao.Reason is not (null or "scheduled")) throw new RecusaDoCrm("Motivo inválido.", 400);
            if (marcacao.Resolved ? c.ResolvedAt is not null && c.ResolvedReason == marcacao.Reason : c.ResolvedAt is null) return Foto(c);
            Conferir(c, marcacao.Version);
            var agora = DateTimeOffset.UtcNow;
            if (marcacao.Resolved)
            {
                c.ResolvedAt = agora; c.ResolvedBy = Eu; c.ResolvedReason = marcacao.Reason;
                if (!c.Closed)
                {
                    c.Resolutions.Add(new(marcacao.Reason == "scheduled" ? "scheduled" : "resolved", "Marcado como resolvido na conversa.", Eu, agora));
                    c.Closed = true; c.ClosedAt = agora;
                }
                c.Audit.Add(new(agora, Nome(Eu), "Marcou como resolvido"));
            }
            else
            {
                c.ResolvedAt = null; c.ResolvedBy = null; c.ResolvedReason = null;
                c.Closed = false; c.ClosedAt = null;
                c.Audit.Add(new(agora, Nome(Eu), "Marcou como não resolvido"));
            }
            Gravar(c, agora);
            return Foto(c);
        }
    }

    public async Task<AppConversation> DevolverAFilaAsync(int usuarioId, string conversaId, AppChange mudanca, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            // O Reassign do CRM (ReceptionHandoffs.cs): só a gestão — a "ana" da prévia é supervisora.
            var c = Achar(conversaId);
            Conferir(c, mudanca.Version);
            if (c.Closed || c.AgentId is null) throw new RecusaDoCrm("O atendimento já está encerrado ou sem responsável. Atualize a conversa.", 409);
            if (mudanca.Queue is null || !Filas.Contains(mudanca.Queue)) throw new RecusaDoCrm("Escolha uma fila válida.", 400);
            if (mudanca.AgentId is not null && Agentes.All(a => a.Id != mudanca.AgentId))
                throw new RecusaDoCrm("O atendente não está habilitado na fila de destino.", 400);
            if (mudanca.AgentId == c.AgentId && mudanca.Queue == c.Queue) throw new RecusaDoCrm("Escolha outro responsável ou outra fila.", 409);
            var contexto = (mudanca.Note ?? "").Trim();
            if (contexto.Length is < 5 or > 2000) throw new RecusaDoCrm("Registre o motivo e o próximo passo em 5 a 2.000 caracteres.", 400);
            var agora = DateTimeOffset.UtcNow;
            c.Notes.Add(new(Guid.NewGuid().ToString("D"), "Reorganização: " + contexto, Eu, agora));
            var antes = $"{c.Queue} / {Pessoa(c.AgentId)}";
            c.AgentId = mudanca.AgentId;
            c.Queue = mudanca.Queue;
            c.Audit.Add(new(agora, Nome(Eu), $"Reorganizou atendimento de {antes} para {c.Queue} / {Pessoa(c.AgentId)}"));
            Gravar(c, agora);
            return Foto(c);
        }
    }

    public async Task<AppConversation> EncerrarAsync(int usuarioId, string conversaId, AppClose encerramento, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            var c = Achar(conversaId);
            Conferir(c, encerramento.Version);
            Dono(c);
            if (!Resultados.TryGetValue(encerramento.Outcome ?? "", out var rotulo)) throw new RecusaDoCrm("Selecione o resultado do atendimento.", 400);
            var resumo = encerramento.Summary?.Trim() ?? "";
            if (resumo.Length is < 5 or > 1500) throw new RecusaDoCrm("Descreva o resultado em 5 a 1.500 caracteres.", 400);
            var agora = DateTimeOffset.UtcNow;
            var retorno = encerramento.Outcome == "followup";
            if (retorno && ((encerramento.NextStep?.Trim().Length ?? 0) is < 5 or > 200
                            || encerramento.DueAt is not { } prazo || prazo <= agora || prazo > agora.AddYears(1)))
                throw new RecusaDoCrm("Informe o próximo passo e um prazo futuro de até um ano.", 400);
            c.Resolutions.Add(new(encerramento.Outcome!, resumo, Eu, agora));
            c.Closed = true;
            c.ClosedAt = agora;
            c.Audit.Add(new(agora, Nome(Eu), "Concluiu: " + rotulo + (retorno ? " · retorno registrado" : "")));
            Gravar(c, agora);
            return Foto(c);
        }
    }

    public async Task<AppConversation> LigarFichaAsync(int usuarioId, string conversaId, AppPatientLink ficha, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            var c = Achar(conversaId);
            if (ficha.Version is { } v) Conferir(c, v);
            if (c.PatientId == ficha.PatientId) return Foto(c);
            var agora = DateTimeOffset.UtcNow;
            var nome = (ficha.Name ?? "").Trim();
            c.Audit.Add(new(agora, Nome(Eu), ficha.PatientId is null
                ? $"Desligou a ficha {c.PatientName} desta conversa."
                : $"Identificou o paciente: ficha {nome} (nº {ficha.PatientId})."));
            c.PatientId = ficha.PatientId;
            c.PatientName = ficha.PatientId is null ? "" : nome;
            Gravar(c, agora);
            return Foto(c);
        }
    }

    /// <summary>
    /// Como o CRM: sobe o arquivo e devolve o anexo. ⚠️ A gravação (<paramref name="gravacao"/>) o CRM de
    /// verdade converte para OGG/Opus com o ffmpeg; aqui ela fica no formato em que chegou (o WebM do
    /// Chromium toca na prévia), com o nome "gravacao" e o tipo AUDIO — e o que não é áudio é recusado
    /// com a mesma frase.
    /// </summary>
    public async Task<AppAttachment> AnexarAsync(int usuarioId, string conversaId, Stream arquivo, string nome, string mime, bool gravacao = false,
        CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        using var memoria = new MemoryStream();
        var bloco = new byte[81920];
        int lidos;
        while ((lidos = await arquivo.ReadAsync(bloco, ct)) > 0)
        {
            if (memoria.Length + lidos > TetoDoAnexo) throw new RecusaDoCrm("Selecione um arquivo de até 16 MB.", 413);
            memoria.Write(bloco, 0, lidos);
        }
        if (memoria.Length == 0) throw new RecusaDoCrm("Selecione um arquivo.", 400);
        lock (trava)
        {
            var c = Achar(conversaId);
            if (c.Sender == RemetenteSms) throw new RecusaDoCrm("SMS envia somente texto: sem modelos, anexos, botões ou citações.", 400);
            if (!c.Closed && c.AgentId is { } dono && dono != Eu)
                throw new RecusaDoCrm("Esta conversa está com outra pessoa. Peça a transferência para anexar.", 409);
            var tipo = string.IsNullOrWhiteSpace(mime) ? "application/octet-stream" : mime.Trim();
            if (gravacao && TipoDoAnexo(tipo) != "AUDIO") throw new RecusaDoCrm("A gravação precisa conter áudio.", 400);
            var nomeFinal = gravacao ? MidiaDaConversa.NomeDaGravacao(tipo) : string.IsNullOrWhiteSpace(nome) ? "arquivo" : nome.Trim();
            var anexo = new Anexo(Guid.NewGuid().ToString("N"), c.Id, nomeFinal, tipo, memoria.ToArray());
            anexos[anexo.Id] = anexo;
            return new AppAttachment(anexo.Id, c.Id, anexo.Nome, anexo.Mime, TipoDoAnexo(anexo.Mime), anexo.Bytes.Length);
        }
    }

    /// <summary>
    /// O arquivo de uma mensagem, pelas mesmas regras do CRM: a ENVIADA pelo anexo (da conversa), a
    /// RECEBIDA pela mensagem com Direction "in". A recebida sem arquivo (o vídeo da semente) volta com
    /// a frase do CRM para mídia que o provedor não entrega — é a foto do "Tentar de novo".
    /// </summary>
    public async Task<ArquivoDaMidia> MidiaAsync(int usuarioId, string conversaId, AppMessage mensagem, CancellationToken ct = default)
    {
        await EntrarAsync(ct);
        lock (trava)
        {
            var c = Achar(conversaId);
            if (MidiaDaConversa.Rota(conversaId, mensagem) is null) throw new RecusaDoCrm(MidiaDaConversa.SemArquivo, 404);
            if (!string.IsNullOrWhiteSpace(mensagem.AttachmentId))
            {
                if (!anexos.TryGetValue(mensagem.AttachmentId, out var a) || a.ConversaId != c.Id) throw new RecusaDoCrm("Arquivo não encontrado.", 404);
                return new ArquivoDaMidia(a.Bytes.ToArray(), a.Mime, a.Nome);
            }
            var m = c.Messages.FirstOrDefault(x => x.Id == mensagem.Id && x.Direction == "in") ?? throw new RecusaDoCrm("Mensagem não encontrada.", 404);
            if (!c.Midias.TryGetValue(m.Id, out var arquivo))
                throw new RecusaDoCrm("Este anexo não possui um endereço de mídia compatível com o provedor do WhatsApp.", 409);
            return arquivo with { Conteudo = arquivo.Conteudo.ToArray() };
        }
    }

    /// <summary>Os bytes de um anexo enviado (para o teste conferir que nada se perdeu).</summary>
    public byte[]? BytesDoAnexo(string id)
    {
        lock (trava) return anexos.TryGetValue(id, out var a) ? a.Bytes.ToArray() : null;
    }

    // ==================================================================== regras do CRM

    private static void Conferir(Conversa c, int versao)
    {
        if (c.Version != versao) throw new RecusaDoCrm("A conversa mudou. Atualize e tente novamente.", 409);
    }

    private static void Dono(Conversa c)
    {
        if (c.Closed || c.AgentId != Eu) throw new RecusaDoCrm("Assuma uma conversa aberta antes de alterar ou responder.", 409);
    }

    /// <summary>Escrever é assumir (TakeForSending do CRM): sem dono assume, encerrada reabre. A de outra pessoa já foi recusada antes.</summary>
    private static void AssumirAoEscrever(Conversa c, DateTimeOffset agora)
    {
        if (!c.Closed && c.AgentId == Eu) return;
        var reabriu = c.Closed;
        c.Closed = false;
        c.ClosedAt = null;
        c.AgentId = Eu;
        c.Audit.Add(new(agora, Nome(Eu), reabriu ? "Reabriu ao escrever para o paciente" : "Assumiu ao escrever para o paciente"));
    }

    /// <summary>A mensagem que vai sair: texto (o SMS sem acento), modelo preenchido ou anexo.</summary>
    private AppMessage Preparar(Conversa c, AppReply r, bool sms)
    {
        if (r.Template is { } escolha)
        {
            var modelo = Modelos.FirstOrDefault(m => m.Name == escolha.Name && m.Language == escolha.Language)
                         ?? throw new RecusaDoCrm("Modelo não aprovado para este número.", 400);
            var valores = escolha.Parameters ?? [];
            if (valores.Length != modelo.Parameters || valores.Any(string.IsNullOrWhiteSpace))
                throw new RecusaDoCrm("Preencha todas as variáveis do modelo.", 400);
            return new AppMessage(r.Id, "out", ModeloDoWhatsApp.Previa(modelo, valores), "TEMPLATE", Eu, default, "sending",
                Template: escolha, ReplyToId: r.ReplyToId);
        }
        if (r.AttachmentId is { } anexoId)
        {
            if (!anexos.TryGetValue(anexoId, out var anexo) || anexo.ConversaId != c.Id) throw new RecusaDoCrm("Anexo não encontrado. Envie o arquivo de novo.", 400);
            return new AppMessage(r.Id, "out", r.Text ?? "", TipoDoAnexo(anexo.Mime), Eu, default, "sending",
                AttachmentId: anexo.Id, FileName: anexo.Nome, ReplyToId: r.ReplyToId);
        }
        return new AppMessage(r.Id, "out", sms ? RelogioDaPrevia.SemAcento(r.Text) : r.Text, "TEXT", Eu, default, "sending", ReplyToId: r.ReplyToId);
    }

    private static string TipoDoAnexo(string mime) => mime.StartsWith("image/", StringComparison.OrdinalIgnoreCase) ? "IMAGE"
        : mime.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) ? "AUDIO"
        : mime.StartsWith("video/", StringComparison.OrdinalIgnoreCase) ? "VIDEO"
        : "DOCUMENT";

    /// <summary>
    /// O recibo do provedor, sem timer: cada leitura leva o envio em voo um passo adiante, com
    /// Version e UpdatedAt novos (como o <c>Receipts</c> do CRM grava). <paramref name="so"/>
    /// limita à conversa aberta.
    /// </summary>
    private void AvancarEnvios(Conversa? so)
    {
        if (emVoo.Count == 0) return;
        var agora = DateTimeOffset.UtcNow;
        foreach (var c in so is null ? conversas : new List<Conversa> { so })
        {
            var mudou = false;
            for (var i = 0; i < c.Messages.Count; i++)
            {
                var m = c.Messages[i];
                if (!emVoo.Contains(m.Id)) continue;
                var proximo = m.Status switch { "sending" => "accepted", "accepted" => "delivered", "delivered" => "seen", _ => null };
                if (proximo is null) continue;
                c.Messages[i] = m with { Status = proximo };
                if (proximo == "seen") emVoo.Remove(m.Id);
                mudou = true;
            }
            if (mudou) Gravar(c, agora);
        }
    }

    private static void Gravar(Conversa c, DateTimeOffset agora)
    {
        // Como o CRM (NormalizeConversationWorkflow): encerrar, trocar o responsável ou a fila derruba o pedido pendente.
        if (c.Pedido is not null && (c.Closed || c.AgentId != c.DonoDoPedido || c.Queue != c.FilaDeOrigem))
        {
            c.Audit.Add(new(agora, "Sistema", "Solicitação de transferência invalidada: O atendimento foi encerrado ou teve o responsável/fila alterado."));
            c.Decidir("invalidated");
        }
        c.Version++;
        c.UpdatedAt = agora;
    }

    private Conversa Achar(string id)
        => conversas.FirstOrDefault(c => c.Id == id) ?? throw new RecusaDoCrm("Conversa não encontrada.", 404);

    private int Lidas(Conversa c, int usuarioId)
        => lidas.TryGetValue((usuarioId, c.Id), out var n) ? n : Math.Max(0, c.Recebidas - c.NaoLidasIniciais);

    private static string Nome(string? agente) => Agentes.FirstOrDefault(a => a.Id == agente)?.Name ?? agente ?? "";

    private static string Pessoa(string? agente) => agente is null ? "fila sem responsável" : Nome(agente);

    // ==================================================================== entrada, falhas e fichas

    /// <summary>O que toda chamada passa antes de responder: o modo de falha, o endereço e as fichas.</summary>
    private async Task EntrarAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        switch (Modo)
        {
            case ModoDoCrm.ForaDoAr: throw new CrmIndisponivel(ClienteDoCrmHttp.ForaDoAr);
            case ModoDoCrm.NaoConfigurado: throw new CrmNaoConfigurado();
        }
        if (!await EnderecoConfiguradoAsync(forcar: false, ct)) throw new CrmNaoConfigurado();
        await ProcurarFichasAsync(ct);
    }

    /// <summary>O endereço do CRM nas Configurações (relido a cada 30 s, como o cliente de verdade).</summary>
    private async Task<bool> EnderecoConfiguradoAsync(bool forcar, CancellationToken ct)
    {
        if (escopos is null) return true;
        lock (trava)
            if (!forcar && endereco is { } lido && DateTimeOffset.UtcNow - lido.LidoEm < ValidadeDoEndereco) return lido.Configurado;
        await leituraDoBanco.WaitAsync(ct);
        try
        {
            await using var escopo = escopos.CreateAsyncScope();
            var valor = await escopo.ServiceProvider.GetRequiredService<ParametrosService>().ObterEnderecoDoCrmAsync(ct);
            lock (trava) endereco = (valor is not null, DateTimeOffset.UtcNow);
            return valor is not null;
        }
        finally { leituraDoBanco.Release(); }
    }

    /// <summary>
    /// Liga cada conversa conferida à ficha que a semente criou: pelo NOME, conferindo o TELEFONE
    /// (ver o resumo da classe). Uma vez só; sem banco, ou sem a ficha, a conversa fica sem ficha.
    /// </summary>
    private async Task ProcurarFichasAsync(CancellationToken ct)
    {
        if (escopos is null) return;
        lock (trava) if (fichasProcuradas) return;
        await leituraDoBanco.WaitAsync(ct);
        try
        {
            lock (trava) if (fichasProcuradas) return;
            List<Conversa> aLigar;
            lock (trava) aLigar = conversas.Where(c => c.Ficha is not null).ToList();
            var nomes = aLigar.Select(c => c.Ficha!.Nome).Distinct().ToList();
            await using var escopo = escopos.CreateAsyncScope();
            var db = escopo.ServiceProvider.GetRequiredService<ClinicaDbContext>();
            var fichas = await db.Pacientes.AsNoTracking().Where(p => nomes.Contains(p.Nome))
                .Select(p => new { p.Id, p.Nome, p.Telefone }).ToListAsync(ct);
            lock (trava)
            {
                foreach (var c in aLigar)
                {
                    var achada = fichas.Where(p => p.Nome == c.Ficha!.Nome && ConversasNaTela.MesmoTelefone(p.Telefone, c.Ficha.Telefone))
                        .OrderBy(p => p.Id).FirstOrDefault();
                    if (achada is null) continue;
                    c.PatientId = achada.Id;
                    c.PatientName = achada.Nome;
                    // A conversa que a clínica começou mostra quando a ficha foi ligada (com o número de verdade).
                    if (c.FichaLigadaEm is { } quando)
                        c.Audit.Add(new(quando, c.FichaLigadaPor, $"Identificou o paciente: ficha {achada.Nome} (nº {achada.Id})."));
                }
                fichasProcuradas = true;
            }
        }
        finally { leituraDoBanco.Release(); }
    }

    // ==================================================================== as fotos devolvidas

    private AppConversation Foto(Conversa c) => new(c.Id, c.Name, c.Contact, c.Channel, c.Sender, c.Queue, c.AgentId, c.Closed,
        c.Version, c.UpdatedAt, c.LastIncoming, c.PatientId, c.PatientName, c.Messages.ToArray(), c.Notes.ToArray(),
        c.Audit.OrderBy(a => a.At).ToArray(), c.Resolutions.ToArray(), c.ClosedAt, c.Pedido,
        Labels: c.Labels.ToArray(), Typing: EscrevendoNaPrevia.GetValueOrDefault(c.Id, []), Scheduled: c.Agendadas.ToArray(),
        InboxState: c.Situacao, ResolvedAt: c.ResolvedAt, ResolvedBy: c.ResolvedBy, ResolvedReason: c.ResolvedReason);

    private AppConversationSummary Linha(Conversa c, int usuarioId)
    {
        var ultima = c.Messages.LastOrDefault();
        var ultimaSaida = c.Messages.LastOrDefault(m => m.Direction == "out");
        return new AppConversationSummary(c.Id, c.Name, c.Contact, c.Channel, c.Sender, c.Queue, c.AgentId, c.Closed, c.Version,
            c.UpdatedAt, c.LastIncoming, c.PatientId, c.PatientName, Math.Max(0, c.Recebidas - Lidas(c, usuarioId)),
            ultima is null ? "Nova conversa" : ultima.Text.Length > 0 ? ultima.Text : ultima.FileName ?? ultima.Type,
            AwaitingMenu: false, DeliveryAttention: ultimaSaida?.Status is "failed" or "uncertain",
            Resolution: c.Closed ? c.Resolutions.LastOrDefault() : null, c.ClosedAt,
            PreviewDirection: ultima?.Direction ?? "in", PreviewStatus: ultima?.Status ?? "",
            // A regra do CRM (Program.cs): a etiqueta só vale enquanto o paciente espera a clínica.
            Semdor: SemDor != ModoDoSemDor.Desligado && !c.Closed && ultima?.Direction == "in" ? Etiquetas.GetValueOrDefault(c.Id) : null,
            PendingTransfer: c.Pedido, Labels: c.Labels.ToArray(), Pinned: fixadas.Contains(c.Id),
            InboxState: c.Situacao, ResolvedAt: c.ResolvedAt, ResolvedBy: c.ResolvedBy, ResolvedReason: c.ResolvedReason);
    }

    private sealed record Anexo(string Id, string ConversaId, string Nome, string Mime, byte[] Bytes);

    /// <summary>Uma conversa como o CRM a guarda (mutável; só se mexe dentro da trava).</summary>
    private sealed class Conversa(string id, string nome, string contato, string remetente)
    {
        public string Id { get; } = id;
        public string Name { get; } = nome;
        public string Contact { get; } = contato;
        public string Sender { get; } = remetente;
        public string Channel => Sender == RemetenteSms ? "sms" : "whatsapp";
        public string Queue { get; set; } = "Recepção";
        public string? AgentId { get; set; }
        public bool Closed { get; set; }
        public DateTimeOffset? ClosedAt { get; set; }
        public int Version { get; set; }
        public DateTimeOffset UpdatedAt { get; set; }
        public DateTimeOffset LastIncoming { get; set; }
        public int? PatientId { get; set; }
        public string PatientName { get; set; } = "";
        /// <summary>"Resolvido" (dez/2026), como o CRM guarda: a mensagem nova do paciente limpa (ver a recebida abaixo).</summary>
        public DateTimeOffset? ResolvedAt { get; set; }
        public string? ResolvedBy { get; set; }
        public string? ResolvedReason { get; set; }
        /// <summary>O InboxState do CRM (SituacaoDaConversa.Estado): resolved | window-closed | attend.</summary>
        public string Situacao => ResolvedAt is not null ? "resolved"
            : Channel == "whatsapp" && DateTimeOffset.UtcNow - LastIncoming >= ConversasNaTela.DuracaoDaJanela ? "window-closed" : "attend";
        public List<AppMessage> Messages { get; } = new();
        public List<AppNote> Notes { get; } = new();
        public List<AppAudit> Audit { get; } = new();
        public List<AppResolution> Resolutions { get; } = new();
        public int NaoLidasIniciais { get; set; }
        /// <summary>As etiquetas da conversa (ids de <see cref="EtiquetasDaClinica"/>), como o CRM guarda (§15).</summary>
        public List<string> Labels { get; } = new();
        /// <summary>"Enviar mais tarde" (§16), como o CRM devolve em AppConversation.Scheduled.</summary>
        public List<AppScheduledMessage> Agendadas { get; } = new();

        /// <summary>O pedido de transferência para uma pessoa que espera o aceite (o AppPendingTransfer do CRM).</summary>
        public AppPendingTransfer? Pedido { get; private set; }
        /// <summary>Com quem e em que fila a conversa estava quando o pedido nasceu (mudou, o pedido cai), e para que fila ele leva.</summary>
        public string? DonoDoPedido { get; private set; }
        public string FilaDeOrigem { get; private set; } = "";
        public string FilaDoPedido { get; private set; } = "";
        /// <summary>Os pedidos já decididos (id → ação): repetir a mesma decisão é inofensivo, como no CRM.</summary>
        public Dictionary<string, string> Decididos { get; } = new();

        public void Pedir(AppPendingTransfer pedido, string fila)
        {
            Pedido = pedido;
            DonoDoPedido = AgentId;
            FilaDeOrigem = Queue;
            FilaDoPedido = fila;
        }

        public void Decidir(string acao)
        {
            if (Pedido is null) return;
            Decididos[Pedido.Id] = acao;
            Pedido = null;
        }

        /// <summary>A ficha que a recepção já conferiu (procurada no banco na primeira chamada).</summary>
        public PessoasDoWhatsApp.Pessoa? Ficha { get; set; }
        public DateTimeOffset? FichaLigadaEm { get; set; }
        public string FichaLigadaPor { get; set; } = "";

        /// <summary>O arquivo de cada mensagem RECEBIDA com mídia (a que não está aqui, o "provedor" não entrega).</summary>
        public Dictionary<string, ArquivoDaMidia> Midias { get; } = new();

        /// <summary>Os anexos das mensagens que a semente "enviou" (vão para o dicionário de anexos do CRM).</summary>
        public List<Anexo> AnexosDaSemente { get; } = new();

        public int Recebidas => Messages.Count(m => m.Direction == "in");
        public DateTimeOffset UltimaAtividade => Messages.Count == 0 ? UpdatedAt : Messages.Max(m => m.At);

        private int seq;

        public Conversa Recebida(DateTimeOffset at, string texto)
        {
            Messages.Add(new AppMessage($"wamid.previa.{Id[^4..]}.{++seq}", "in", texto, "TEXT", null, at, "received"));
            if (at > LastIncoming) LastIncoming = at;
            if (ResolvedAt is { } r && at > r) { ResolvedAt = null; ResolvedBy = null; ResolvedReason = null; }
            return Tocar(at);
        }

        /// <summary>Uma recebida com mídia (Type do CRM: IMAGE, AUDIO, VIDEO, DOCUMENT); <paramref name="arquivo"/> nulo = o provedor não entrega.
        /// <paramref name="figurinha"/>: a figurinha do WhatsApp (IMAGE com AppMessage.Sticker).</summary>
        public Conversa RecebidaComMidia(DateTimeOffset at, string tipo, string legenda, ArquivoDaMidia? arquivo, bool figurinha = false)
        {
            var id = $"wamid.previa.{Id[^4..]}.{++seq}";
            Messages.Add(new AppMessage(id, "in", legenda, tipo, null, at, "received", FileName: arquivo?.Nome, Sticker: figurinha));
            if (arquivo is not null) Midias[id] = arquivo;
            if (at > LastIncoming) LastIncoming = at;
            if (ResolvedAt is { } r && at > r) { ResolvedAt = null; ResolvedBy = null; ResolvedReason = null; }
            return Tocar(at);
        }

        /// <summary>Uma enviada com anexo (como a tela manda: o anexo sobe antes, o envio leva o AttachmentId).</summary>
        public Conversa EnviadaComAnexo(DateTimeOffset at, string agente, string legenda, string tipo, ArquivoDaMidia arquivo, string status)
        {
            var anexo = new Anexo(Guid.NewGuid().ToString("N"), Id, arquivo.Nome ?? "arquivo", arquivo.Mime, arquivo.Conteudo);
            AnexosDaSemente.Add(anexo);
            Messages.Add(new AppMessage(Guid.NewGuid().ToString("D"), "out", legenda, tipo, agente, at, status, AttachmentId: anexo.Id, FileName: anexo.Nome));
            return Tocar(at);
        }

        public Conversa Enviada(DateTimeOffset at, string? agente, string texto, string status, AppTemplateSelection? modelo = null)
        {
            Messages.Add(new AppMessage(Guid.NewGuid().ToString("D"), "out", texto, modelo is null ? "TEXT" : "TEMPLATE", agente, at, status, Template: modelo));
            return Tocar(at);
        }

        public Conversa Nota(DateTimeOffset at, string agente, string texto)
        {
            Notes.Add(new AppNote(Guid.NewGuid().ToString("D"), texto, agente, at));
            return Tocar(at);
        }

        public Conversa Evento(DateTimeOffset at, string ator, string acao)
        {
            Audit.Add(new AppAudit(at, ator, acao));
            return Tocar(at);
        }

        public Conversa Encerrada(DateTimeOffset at, string agente, string resultado, string resumo)
        {
            Resolutions.Add(new AppResolution(resultado, resumo, agente, at));
            Audit.Add(new AppAudit(at, Nome(agente), "Concluiu: " + Resultados[resultado]));
            Closed = true;
            ClosedAt = at;
            return Tocar(at);
        }

        public Conversa Reaberta(DateTimeOffset at)
        {
            Closed = false;
            ClosedAt = null;
            AgentId = null;
            return Evento(at, "Sistema", "Reaberta após nova mensagem");
        }

        private Conversa Tocar(DateTimeOffset at)
        {
            Version++;
            if (at > UpdatedAt) UpdatedAt = at;
            return this;
        }
    }

    // ==================================================================== as conversas do mockup

    private static AppTemplateSelection Modelo(string nome, params string[] valores) => new(nome, "pt_BR", valores);

    private static string Texto(string nome, params string[] valores)
        => ModeloDoWhatsApp.Previa(Modelos.Single(m => m.Name == nome), valores);

    /// <summary>
    /// As nove conversas de <c>CONVERSAS</c> do mockup, nas horas do <see cref="RelogioDaPrevia"/>.
    /// Os horários que as mensagens citam são OS DA AGENDA que a semente marca (a mesma conta).
    /// Onde o mockup simplifica o que o CRM faz, vale o CRM: quem anotou ou escreveu é o dono da
    /// conversa (escrever é assumir), e a conversa encerrada que recebe mensagem reabre sem dono.
    /// </summary>
    private static List<Conversa> Semear()
    {
        DateTimeOffset T(int dias, int h, int m, int s = 0) => RelogioDaPrevia.EmUtc(dias, h, m, s);
        var R = RelogioDaPrevia.Em;
        var ana = Nome(Eu);
        var bruna = Nome("bruna");
        var lista = new List<Conversa>();

        // ----- Maria: "não vem" hoje 14:00; Ana ofereceu dois horários; a resposta nova não foi lida.
        var sessaoMaria = R(0, 14, 0);
        var opcao1 = R(4, 14, 0);
        var opcao2 = R(6, 9, 30);
        var maria = new Conversa(Ids.Maria, PessoasDoWhatsApp.Maria.Nome, PessoasDoWhatsApp.Maria.NoCrm, RemetenteWhatsApp)
            { Ficha = PessoasDoWhatsApp.Maria, NaoLidasIniciais = 1 };
        maria.Evento(T(-1, 16, 19), bruna, "Assumiu ao escrever para o paciente")
            .Enviada(T(-1, 16, 20), "bruna", $"Boa tarde, Maria! Lembrando que amanhã às {RelogioDaPrevia.Hora(sessaoMaria)} você tem acupuntura com a Dra. Helena. "
                + "Qualquer coisa é só responder por aqui.", "seen")
            .Encerrada(T(-1, 16, 24), "bruna", "information", "Lembrete da sessão de amanhã enviado.")
            .Enviada(T(0, 6, 0), "automation", Texto(ModeloLembrete, "Maria", "hoje às " + RelogioDaPrevia.Hora(sessaoMaria)), "seen",
                Modelo(ModeloLembrete, "Maria", "hoje às " + RelogioDaPrevia.Hora(sessaoMaria)))
            .Recebida(T(0, 9, 58), "Bom dia! Não vou conseguir ir hoje, posso remarcar?")
            .Reaberta(T(0, 9, 58))
            .Recebida(T(0, 9, 58, 20), "Surgiu um compromisso no trabalho 😕")
            .Evento(T(0, 9, 58, 21), "Paciente", "Paciente pediu remarcação; horário original mantido até a equipe combinar o novo")
            .Evento(T(0, 9, 59), "Agenda da clínica", "A agenda da clínica registrou: Não vem — remarcar (o horário continua marcado até a recepção combinar o novo)")
            .Evento(T(0, 10, 1), ana, "Assumiu o atendimento humano; respostas automáticas suspensas");
        maria.AgentId = Eu;
        maria.Nota(T(0, 10, 2), Eu, "Ela prefere o período da tarde. Oferecer terça ou quinta com a Dra. Helena.")
            .Enviada(T(0, 10, 5), Eu, $"Bom dia, Maria! Sem problema. Tenho {RelogioDaPrevia.Quando(opcao1)} ou {RelogioDaPrevia.Quando(opcao2)} "
                + "com a Dra. Helena. Qual prefere?", "seen")
            .Recebida(T(0, 10, 9), $"{char.ToUpper(RelogioDaPrevia.DiaDaSemana(opcao1)[0])}{RelogioDaPrevia.DiaDaSemana(opcao1)[1..]} às {RelogioDaPrevia.HoraFalada(opcao1)} fica ótimo");
        // As FOTOS dos tiques (dez/2026): com CLINICA_PREVIA_CRM=tiques a Maria ganha uma resposta em cada estado do envio —
        // os testes nunca ligam isto (a conversa deles fica como sempre foi).
        if (string.Equals(Environment.GetEnvironmentVariable(VariavelDoModo)?.Trim(), "tiques", StringComparison.OrdinalIgnoreCase))
            maria.Enviada(T(0, 10, 10), Eu, "Combinado, Maria!", "seen")
                .Enviada(T(0, 10, 11), Eu, "Vou reservar o seu horário.", "delivered")
                .Enviada(T(0, 10, 12), Eu, "Já está na agenda.", "accepted")
                .Enviada(T(0, 10, 13), Eu, "Qualquer coisa é só chamar.", "uncertain")
                .Enviada(T(0, 10, 14), Eu, "Até lá!", "failed");
        lista.Add(maria);

        // ----- Novo contato: sem ficha, duas mensagens sem resposta.
        var novo = new Conversa(Ids.NovoContato, PessoasDoWhatsApp.NovoContato.NoCrm, PessoasDoWhatsApp.NovoContato.NoCrm, RemetenteWhatsApp)
            { NaoLidasIniciais = 2 };
        // O menu automático do CRM antes de alguém entrar (F3, pedido do dono 24/11: a tela o mostra COMPACTO, numa linha).
        novo.Enviada(T(0, 9, 26), "automation", "Olá! Para agilizar, escolha o atendimento:\n\n1. Clínica da dor\n_Bloqueios e infiltrações._\n\n"
                + "2. Acupuntura\n_Sessões com hora marcada._\n\n3. Outras especialidades\n_Consultas com a equipe._", "seen")
            .Recebida(T(0, 9, 27), "2")
            .Enviada(T(0, 9, 27), "automation", "Certo! Seu atendimento foi encaminhado para *Acupuntura*. Em instantes nossa equipe continua por aqui.", "seen")
            .Recebida(T(0, 9, 29), "Bom dia, gostaria de saber o valor da acupuntura")
            .Recebida(T(0, 9, 30), "É para a minha mãe, 72 anos, dor no joelho");
        lista.Add(novo);

        // ----- Terezinha: o telefone está em DUAS fichas (ela e o filho Pedro); a conversa não tem ficha.
        var sessaoPedro = R(1, 9, 0);
        var terezinha = new Conversa(Ids.Terezinha, PessoasDoWhatsApp.Terezinha.Nome, PessoasDoWhatsApp.Terezinha.NoCrm, RemetenteWhatsApp)
            { NaoLidasIniciais = 1 };
        terezinha.Enviada(T(0, 6, 0), "automation", Texto(ModeloLembrete, "Pedro", "amanhã às " + RelogioDaPrevia.Hora(sessaoPedro)), "seen",
                Modelo(ModeloLembrete, "Pedro", "amanhã às " + RelogioDaPrevia.Hora(sessaoPedro)))
            .Recebida(T(0, 9, 12), "O Pedro vai sim amanhã, obrigada");
        lista.Add(terezinha);

        // ----- Carlos: janela de 24 h fechada; o lembrete de hoje foi lido e ficou sem resposta.
        var sessaoCarlos = R(0, 16, 0);
        var carlos = new Conversa(Ids.Carlos, PessoasDoWhatsApp.Carlos.Nome, PessoasDoWhatsApp.Carlos.NoCrm, RemetenteWhatsApp)
            { Ficha = PessoasDoWhatsApp.Carlos, AgentId = Eu };
        carlos.Evento(T(-2, 10, 58), ana, "Assumiu ao escrever para o paciente")
            .Enviada(T(-2, 10, 58), Eu, $"Bom dia, Carlos! Sua próxima sessão de BSV ficou para {RelogioDaPrevia.Quando(sessaoCarlos)} com o Dr. Marcos, combinado?", "seen")
            .Recebida(T(-2, 11, 5), "Ok, obrigado")
            .Enviada(T(0, 6, 0), "automation", Texto(ModeloLembrete, "Carlos", "hoje às " + RelogioDaPrevia.Hora(sessaoCarlos)), "seen",
                Modelo(ModeloLembrete, "Carlos", "hoje às " + RelogioDaPrevia.Hora(sessaoCarlos)))
            .Nota(T(0, 10, 10), Eu, $"Lembrete lido às {RelogioDaPrevia.Hora(R(0, 7, 12))} e sem resposta. Se ele não responder, ligo depois do almoço.");
        lista.Add(carlos);

        // ----- João: confirmou pelo WhatsApp.
        var sessaoJoao = R(0, 15, 0);
        var joao = new Conversa(Ids.Joao, PessoasDoWhatsApp.Joao.Nome, PessoasDoWhatsApp.Joao.NoCrm, RemetenteWhatsApp)
            { Ficha = PessoasDoWhatsApp.Joao, AgentId = Eu };
        joao.Enviada(T(0, 6, 0), "automation", Texto(ModeloLembrete, "João", "hoje às " + RelogioDaPrevia.Hora(sessaoJoao)), "seen",
                Modelo(ModeloLembrete, "João", "hoje às " + RelogioDaPrevia.Hora(sessaoJoao)))
            // O pedido médico em PDF e um vídeo que o provedor não entregou (a foto do "Tentar de novo").
            .RecebidaComMidia(T(0, 9, 38), "DOCUMENT", "", MidiaDeExemplo.PedidoMedico)
            .RecebidaComMidia(T(0, 9, 39), "VIDEO", "O exercício que a fisio passou", null)
            .Recebida(T(0, 9, 40), "Confirmado, obrigado!")
            .Evento(T(0, 9, 40, 5), "Paciente", "Confirmação recebida; atualização da agenda pendente")
            .Evento(T(0, 9, 40, 30), "Agenda da clínica", "A agenda da clínica registrou a confirmação do horário")
            .Evento(T(0, 9, 41), ana, "Assumiu ao escrever para o paciente")
            .Enviada(T(0, 9, 41), Eu, $"Perfeito, João! Até as {RelogioDaPrevia.HoraFalada(sessaoJoao)} 🙂", "seen");
        lista.Add(joao);

        // ----- Roberto: remarcou ontem; a última mensagem é da clínica (aguardando o paciente).
        var sessaoRoberto = R(6, 9, 30);
        var roberto = new Conversa(Ids.Roberto, PessoasDoWhatsApp.Roberto.Nome, PessoasDoWhatsApp.Roberto.NoCrm, RemetenteWhatsApp)
            { Ficha = PessoasDoWhatsApp.Roberto, AgentId = Eu };
        roberto.Recebida(T(-1, 16, 48), "Boa tarde, preciso trocar a sessão da semana que vem, dá pra ser de manhã?")
            // A mídia (24/10): a foto do pedido e a nota de voz que o paciente mandou; o PDF que a Ana mandou.
            .RecebidaComMidia(T(-1, 16, 49), "IMAGE", "Esse é o pedido do médico", MidiaDeExemplo.Foto)
            .RecebidaComMidia(T(-1, 16, 50), "AUDIO", "", MidiaDeExemplo.NotaDeVoz)
            .Evento(T(-1, 16, 55), ana, "Assumiu ao escrever para o paciente")
            .Enviada(T(-1, 16, 55), Eu, $"Boa tarde, Roberto! Tenho {RelogioDaPrevia.Quando(sessaoRoberto)} com a Dra. Helena. Serve?", "seen")
            .Recebida(T(-1, 17, 2), "Serve sim")
            .RecebidaComMidia(T(-1, 17, 2, 20), "IMAGE", "", MidiaDeExemplo.Figurinha, figurinha: true)
            .Evento(T(-1, 17, 3), "Agenda da clínica", "Clínica confirmou remarcação do horário #1. Nenhuma mensagem enviada ao paciente.")
            .EnviadaComAnexo(T(-1, 17, 3, 10), Eu, "Seguem as orientações para o dia do BSV.", "DOCUMENT", MidiaDeExemplo.Orientacoes, "seen")
            .Enviada(T(-1, 17, 3, 30), Eu, $"Fica combinado então, Roberto. Até {RelogioDaPrevia.DiaDaSemana(sessaoRoberto)}!", "delivered");
        // O "Serve sim" responde CITANDO a oferta (nov/2026, a citação do WhatsApp na prévia): o balão mostra o bloco e leva a ela.
        var oferta = roberto.Messages.First(m => m.Direction == "out" && m.Text.StartsWith("Boa tarde, Roberto!", StringComparison.Ordinal));
        var serveSim = roberto.Messages.FindIndex(m => m.Text == "Serve sim");
        roberto.Messages[serveSim] = roberto.Messages[serveSim] with { ReplyToId = oferta.Id };
        lista.Add(roberto);

        // ----- Fernanda: retenção — o convite foi ontem, pelo modelo (a janela estava fechada desde a última sessão).
        var fernanda = new Conversa(Ids.Fernanda, PessoasDoWhatsApp.Fernanda.Nome, PessoasDoWhatsApp.Fernanda.NoCrm, RemetenteWhatsApp)
            { Ficha = PessoasDoWhatsApp.Fernanda };
        fernanda.Evento(T(-20, 10, 18), bruna, "Assumiu o atendimento humano; respostas automáticas suspensas");
        fernanda.AgentId = "bruna";
        fernanda.Recebida(T(-20, 10, 20), "Obrigada pela sessão de hoje! Até semana que vem")
            .Encerrada(T(-20, 10, 31), "bruna", "information", "Agradeceu a sessão.")
            .Evento(T(-1, 15, 10), bruna, "Reabriu ao escrever para o paciente");
        fernanda.Closed = false;
        fernanda.ClosedAt = null;
        fernanda.Enviada(T(-1, 15, 10, 5), "bruna", Texto(ModeloRecall, "Fernanda"), "delivered", Modelo(ModeloRecall, "Fernanda"));
        lista.Add(fernanda);

        // ----- Antônio: por SMS (sem acento) e encerrada com "Agendamento realizado".
        var sessaoAntonio = R(3, 10, 0);
        var antonio = new Conversa(Ids.Antonio, PessoasDoWhatsApp.Antonio.Nome, PessoasDoWhatsApp.Antonio.NoCrm, RemetenteSms)
            { Ficha = PessoasDoWhatsApp.Antonio, AgentId = "bruna" };
        antonio.Recebida(T(-1, 11, 2), "Bom dia quero marcar o bloqueio")
            .Evento(T(-1, 11, 20), bruna, "Assumiu ao escrever para o paciente")
            .Enviada(T(-1, 11, 20, 5), "bruna", RelogioDaPrevia.SemAcento(
                $"Bom dia, Sr. Antônio! Marquei o BSV para {RelogioDaPrevia.Quando(sessaoAntonio)} com o Dr. Marcos. Chegue 15 min antes."), "delivered")
            .Recebida(T(-1, 11, 28), "Ta bom obrigado")
            .Encerrada(T(-1, 11, 30), "bruna", "scheduled", $"BSV marcado para {RelogioDaPrevia.Quando(sessaoAntonio)} com o Dr. Marcos.");
        lista.Add(antonio);

        // ----- Alzira: respondeu ao convite de retorno (o caso pede o "Como foi?").
        var alzira = new Conversa(Ids.Alzira, PessoasDoWhatsApp.Alzira.Nome, PessoasDoWhatsApp.Alzira.NoCrm, RemetenteWhatsApp)
            { Ficha = PessoasDoWhatsApp.Alzira, AgentId = "bruna", NaoLidasIniciais = 1, FichaLigadaEm = T(-2, 15, 11, 30), FichaLigadaPor = bruna };
        alzira.Evento(T(-2, 15, 11), bruna, "Criou um novo atendimento. Aguardando envio de modelo ou mensagem do contato.")
            .Enviada(T(-2, 15, 12), "bruna", Texto(ModeloRecall, "Alzira"), "seen", Modelo(ModeloRecall, "Alzira"))
            .Recebida(T(-1, 17, 40), "Oi Bruna, obrigada por lembrar. Eu quero voltar sim, mas só depois da viagem da minha filha, daqui a umas duas semanas")
            .Evento(T(-1, 17, 40, 10), "Recall", "Paciente respondeu ao recall; equipe deve acompanhar o retorno");
        lista.Add(alzira);

        // ----- Lúcia: escreveu de um número sem ficha, com a Bruna; o @SemDor leu como reação ao tratamento (atenção já).
        var lucia = new Conversa(Ids.Lucia, PessoasDoWhatsApp.Lucia.Nome, PessoasDoWhatsApp.Lucia.NoCrm, RemetenteWhatsApp)
            { AgentId = "bruna", NaoLidasIniciais = 1 };
        lucia.Evento(T(-1, 15, 40), bruna, "Assumiu ao escrever para o paciente")
            .Enviada(T(-1, 15, 40, 5), "bruna", "Boa tarde, Lúcia! Qualquer dúvida depois da sessão, é só escrever por aqui.", "seen")
            .Recebida(T(0, 10, 6), "Bom dia. Depois da acupuntura de ontem o braço ficou inchado e vermelho onde colocaram a agulha, e está doendo. É normal?")
            // A Bruna está no caixa e pediu para a Ana assumir (R7): a Ana vê "Bruna Reis quer passar esta conversa para você".
            .Evento(T(0, 10, 9), bruna, "Solicitou transferência para " + ana + " / Recepção; aguardando aceite");
        lucia.Pedir(new AppPendingTransfer("0f6a1e2b-7000-4c3d-9a10-000000000010", "bruna", Eu,
            "Reação no braço depois da acupuntura de ontem. Estou no caixa: você vê com a Dra. Helena?", T(0, 10, 9)), "Recepção");
        lista.Add(lucia);

        return lista;
    }
}
