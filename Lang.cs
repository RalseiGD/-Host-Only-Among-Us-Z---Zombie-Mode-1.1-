// Traducciones. La clave es el texto en español; orden: inglés, portugués, francés, italiano.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using AmongUs.Data;
using BepInEx.Configuration;

namespace ZombieInfectionMod
{
    internal static class L
    {
        private static readonly string[] Codes = { "en", "es", "pt", "fr", "it" };
        private static readonly string[] Names = { "English", "Español", "Português", "Français", "Italiano" };
        private static ConfigEntry<string> saved;
        private static int chosen = -1;   // -1 = automático: el idioma que tengas puesto en el juego

        private static int current => chosen >= 0 ? chosen : Detect();

        public static string Name => chosen >= 0 ? Names[chosen] : "Auto";

        public static void Init(ConfigFile config)
        {
            // Clave nueva: así quien ya tenía el inglés por defecto pasa a automático
            saved = config.Bind("General", "Idioma", "auto", "auto, en, es, pt, fr, it");
            chosen = Array.IndexOf(Codes, saved.Value);
        }

        public static void Next()
        {
            chosen = chosen + 1 < Codes.Length ? chosen + 1 : -1;
            saved.Value = chosen < 0 ? "auto" : Codes[chosen];
        }

        // Idiomas del juego que el mod no tiene: inglés
        private static int Detect()
        {
            try
            {
                string game = DataManager.Settings.Language.CurrentLanguage.ToString();
                return game switch
                {
                    "Spanish" or "Latam" => 1,
                    "Portuguese" or "Brazilian" => 2,
                    "French" => 3,
                    "Italian" => 4,
                    _ => 0
                };
            }
            catch (Exception) { return 0; }   // los ajustes aún no están cargados
        }

        // ── Avisos sobre los personajes: llegan en el idioma del anfitrión y se muestran en el tuyo ──
        private static List<(Regex Pattern, string Key)> notices;
        private static readonly Dictionary<string, string> translated = new();
        private static int translatedFor = -1;

        public static string Localize(string text)
        {
            if (string.IsNullOrEmpty(text) || text[0] != '[') return text;
            int language = current;
            if (language != translatedFor || translated.Count > 500) { translated.Clear(); translatedFor = language; }
            if (translated.TryGetValue(text, out var done)) return done;

            if (notices == null) BuildNotices();
            string result = text;
            foreach (var (pattern, key) in notices)
                result = pattern.Replace(result, match =>
                {
                    string found = T(key).Trim();
                    // Los textos sin corchetes se guardan sin ellos en la tabla
                    return match.Groups[1].Success ? found.Replace("{0}", match.Groups[1].Value) : found;
                });
            return translated[text] = result;
        }

        private static void BuildNotices()
        {
            var keys = new List<string> { "[Comms] ¡Pide el rescate! {0}s", "[Comms] ¡Quédate 3s!" };
            foreach (var (key, _) in TagColors.Notices)
                if (key != "[Comms]") keys.Add(key);

            notices = new();
            foreach (var key in keys)
                foreach (var variant in Variants(key))
                {
                    string plain = variant.Trim();
                    string pattern = Regex.Escape(plain).Replace(@"\{0}", @"(\d+)");
                    // Sin corchetes propios solo vale como aviso completo: así no se traduce un nombre
                    if (plain[0] != '[') pattern = @"(?<=\[| · )" + pattern + @"(?=\]| · )";
                    notices.Add((new Regex(pattern), key));
                }
        }

        public static string T(string es, params object[] args)
        {
            string text = es;
            int language = current;
            if (language != 1 && Table.TryGetValue(es, out var t)) text = t[language == 0 ? 0 : language - 1];
            return args.Length == 0 ? text : string.Format(text, args);
        }

        // El texto en español y todas sus traducciones: el anfitrión puede usar otro idioma que tú
        public static IEnumerable<string> Variants(string es)
        {
            yield return es;
            if (Table.TryGetValue(es, out var all))
                foreach (var text in all) yield return text;
        }

        private static readonly Dictionary<string, string[]> Table = new()
        {
            ["Superviviente"] = new[] { "Survivor", "Sobrevivente", "Survivant", "Sopravvissuto" },
            ["Policía"] = new[] { "Police", "Policial", "Policier", "Poliziotto" },
            ["¡Pide el rescate en Comunicaciones!"] = new[] { "Call for rescue at Comms!", "Peça resgate nas Comunicações!", "Demandez les secours aux Communications !", "Chiedi soccorso alle Comunicazioni!" },
            ["¡Rescate solicitado!"] = new[] { "Rescue requested!", "Resgate solicitado!", "Secours demandés !", "Soccorso richiesto!" },
            ["Nadie pidió el rescate"] = new[] { "No rescue call", "Ninguém pediu resgate", "Aucun appel aux secours", "Nessuna richiesta di soccorso" },
            ["[Comms] ¡Pide el rescate! {0}s"] = new[] { "[Comms] Call for rescue! {0}s", "[Comms] Peça resgate! {0}s", "[Comms] Appelez à l'aide ! {0}s", "[Comms] Chiedi soccorso! {0}s" },
            ["[Comms] ¡Quédate 3s!"] = new[] { "[Comms] Stay 3s!", "[Comms] Fique 3s!", "[Comms] Restez 3s !", "[Comms] Resta 3s!" },
            ["[¡Rescate pedido!]"] = new[] { "[Rescue requested!]", "[Resgate pedido!]", "[Secours demandés !]", "[Soccorso richiesto!]" },
            ["Un policía elegido debe pedir el rescate en Comunicaciones o se suman {0:0}s."] = new[] { "A chosen police must call rescue at Comms or {0:0}s are added.", "Um policial deve pedir resgate nas Comunicações ou somam {0:0}s.", "Un policier choisi doit appeler aux Comms, sinon +{0:0}s.", "Un poliziotto deve chiamare soccorso alle Comms o +{0:0}s." },
            [" Solicitud de rescate"] = new[] { " Rescue call", " Pedido de resgate", " Appel aux secours", " Richiesta di soccorso" },
            ["Un policía al azar debe quedarse 3s en Comunicaciones."] = new[] { "A random police must stay 3s at Comms.", "Um policial aleatório deve ficar 3s nas Comunicações.", "Un policier au hasard doit rester 3s aux Communications.", "Un poliziotto a caso deve restare 3s alle Comunicazioni." },
            ["Plazo para pedirlo: {0:0} s"] = new[] { "Time to call: {0:0} s", "Prazo para pedir: {0:0} s", "Délai pour appeler : {0:0} s", "Tempo per chiamare: {0:0} s" },
            ["Termina antes de que empiece la música."] = new[] { "Ends before the music starts.", "Termina antes de a música começar.", "Se termine avant la musique.", "Finisce prima della musica." },
            ["F8 / Insert para cerrar"] = new[] { "F8 / Insert to close", "F8 / Insert para fechar", "F8 / Insert pour fermer", "F8 / Insert per chiudere" },
            ["Jugar"] = new[] { "Play", "Jogar", "Jouer", "Gioca" },
            ["Reglas"] = new[] { "Rules", "Regras", "Règles", "Regole" },
            ["Objetivo"] = new[] { "Goal", "Objetivo", "Objectif", "Obiettivo" },
            ["Visuales"] = new[] { "Visuals", "Visuais", "Visuels", "Grafica" },
            ["Opciones"] = new[] { "Options", "Opções", "Options", "Opzioni" },
            ["Contagio"] = new[] { "Infection", "Contágio", "Contagion", "Contagio" },
            ["Fantasmas"] = new[] { "Ghosts", "Fantasmas", "Fantômes", "Fantasmi" },
            ["Armas y roles"] = new[] { "Weapons & roles", "Armas e funções", "Armes et rôles", "Armi e ruoli" },
            ["Pruebas (Freeplay)"] = new[] { "Testing (Freeplay)", "Testes (Freeplay)", "Tests (Freeplay)", "Prove (Freeplay)" },
            ["Clima"] = new[] { "Weather", "Clima", "Météo", "Meteo" },
            ["Pantalla"] = new[] { "Screen", "Tela", "Écran", "Schermo" },
            ["Cuánto ven los zombies."] = new[] { "How far zombies see.", "Quanto os zumbis enxergam.", "Ce que voient les zombies.", "Quanto vedono gli zombi." },
            ["Mostrar opciones avanzadas"] = new[] { "Show advanced options", "Mostrar opções avançadas", "Afficher les options avancées", "Mostra opzioni avanzate" },
            ["Ocultar opciones avanzadas"] = new[] { "Hide advanced options", "Ocultar opções avançadas", "Masquer les options avancées", "Nascondi opzioni avanzate" },
            ["Paciente cero: {0}. Duró {1:0}s."] = new[] { "Patient zero: {0}. Lasted {1:0}s.", "Paciente zero: {0}. Durou {1:0}s.", "Patient zéro : {0}. Durée {1:0}s.", "Paziente zero: {0}. Durata {1:0}s." },
            ["Forzar inicio"] = new[] { "Force start", "Forçar início", "Forcer le départ", "Forza avvio" },
            ["Forzar inicio (mínimo 2 jugadores)"] = new[] { "Force start (2 players minimum)", "Forçar início (mínimo 2 jogadores)", "Forcer le départ (2 joueurs minimum)", "Forza avvio (minimo 2 giocatori)" },
            ["Opacidad del fondo: {0}"] = new[] { "Background opacity: {0}", "Opacidade do fundo: {0}", "Opacité du fond : {0}", "Opacità dello sfondo: {0}" },
            ["Súbela si el texto se pierde en el mapa."] = new[] { "Raise it if the text blends into the map.", "Aumente se o texto se perder no mapa.", "Augmentez-la si le texte se voit mal.", "Aumentala se il testo si confonde." },
            ["Personalizar"] = new[] { "Customize", "Personalizar", "Personnaliser", "Personalizza" },
            ["[A tu asesino no]"] = new[] { "[Not your killer]", "[Seu assassino não]", "[Pas votre tueur]", "[Non chi ti uccise]" },
            ["Un fantasma no puede maldecir a quien lo mató."] = new[] { "A ghost cannot curse whoever killed it.", "Um fantasma não amaldiçoa quem o matou.", "Un fantôme ne peut maudire son tueur.", "Un fantasma non può maledire chi l’ha ucciso." },
            [" Proteger a quien mata"] = new[] { " Protect the killer", " Proteger quem mata", " Protéger le tueur", " Proteggi chi uccide" },
            ["El fantasma no puede maldecir a quien lo mató."] = new[] { "The ghost cannot curse its killer.", "O fantasma não amaldiçoa quem o matou.", "Le fantôme ne peut maudire son tueur.", "Il fantasma non maledice chi l’ha ucciso." },
            ["Contagio a {0:0.0} m. Las paredes y los conductos te protegen."] = new[] { "Infection range {0:0.0} m. Walls and vents protect you.", "Contágio a {0:0.0} m. Paredes e dutos protegem você.", "Contagion à {0:0.0} m. Murs et conduits vous protègent.", "Contagio a {0:0.0} m. Muri e condotti ti proteggono." },
            ["Tus avisos aparecen en tu nombre, sobre tu personaje."] = new[] { "Your alerts appear in your name, above your character.", "Seus avisos aparecem no seu nome, sobre o personagem.", "Vos alertes s’affichent dans votre nom, au-dessus de vous.", "I tuoi avvisi compaiono nel nome, sopra il personaggio." },
            ["Al revivir tienes {0:0}s de inmunidad."] = new[] { "On revival you get {0:0}s of immunity.", "Ao reviver você tem {0:0}s de imunidade.", "Au retour, vous avez {0:0}s d’immunité.", "Quando rivivi hai {0:0}s di immunità." },
            ["Con cuchillo, acércate a un zombie para matarlo."] = new[] { "With a knife, get close to a zombie to kill it.", "Com a faca, chegue perto de um zumbi para matá-lo.", "Avec le couteau, approchez un zombie pour le tuer.", "Col coltello, avvicinati a uno zombie per ucciderlo." },
            ["Maldecir: el fantasma sigue cerca {0:0.0}s. Usos por fantasma: {1}."] = new[] { "Curse: the ghost stays close {0:0.0}s. Uses per ghost: {1}.", "Maldição: o fantasma fica perto {0:0.0}s. Usos: {1}.", "Malédiction : le fantôme reste près {0:0.0}s. Usages : {1}.", "Maledizione: il fantasma resta vicino {0:0.0}s. Usi: {1}." },
            ["El Dropship es donde aparecen al empezar en Polus."] = new[] { "The Dropship is where you spawn at the start on Polus.", "A Dropship é onde vocês surgem no início em Polus.", "Le Dropship est le point d’apparition sur Polus.", "Il Dropship è dove comparite all’inizio su Polus." },
            ["Cortas ({0} mensajes)"] = new[] { "Short ({0} messages)", "Curtas ({0} mensagens)", "Courtes ({0} messages)", "Brevi ({0} messaggi)" },
            ["Detalladas ({0} mensajes)"] = new[] { "Detailed ({0} messages)", "Detalhadas ({0} mensagens)", "Détaillées ({0} messages)", "Dettagliate ({0} messaggi)" },
            ["Largo de los mensajes de reglas (usa 100 si el juego te expulsa):"] = new[] { "Rule message length (use 100 if you get kicked):", "Tamanho das mensagens (use 100 se for expulso):", "Longueur des messages (100 si vous êtes expulsé) :", "Lunghezza messaggi (usa 100 se vieni espulso):" },
            ["Inicio"] = new[] { "Home", "Início", "Accueil", "Inizio" },
            ["Rápida"] = new[] { "Quick", "Rápida", "Rapide", "Rapida" },
            ["Clásica"] = new[] { "Classic", "Clássica", "Classique", "Classica" },
            ["Caos"] = new[] { "Chaos", "Caos", "Chaos", "Caos" },
            ["Elige un estilo de partida:"] = new[] { "Pick a game style:", "Escolha um estilo de partida:", "Choisissez un style de partie :", "Scegli uno stile di partita:" },
            ["Solo el anfitrión puede cambiar la partida."] = new[] { "Only the host can change the game.", "Só o anfitrião pode mudar a partida.", "Seul l’hôte peut modifier la partie.", "Solo l’host può modificare la partita." },
            ["¿Seguro? Pulsa otra vez"] = new[] { "Sure? Press again", "Tem certeza? Aperte de novo", "Sûr ? Appuyez encore", "Sicuro? Premi di nuovo" },
            ["Tus ajustes actuales se guardan solos."] = new[] { "Your current settings save automatically.", "Seus ajustes são salvos automaticamente.", "Vos réglages sont enregistrés automatiquement.", "Le impostazioni si salvano da sole." },
            [" Modo cura (solo MIRA HQ)"] = new[] { " Cure mode (MIRA HQ only)", " Modo cura (só MIRA HQ)", " Mode remède (MIRA HQ seul)", " Modalità cura (solo MIRA HQ)" },
            ["Los policías ganan curando a todos los zombies."] = new[] { "Police win by curing every zombie.", "A polícia vence curando todos os zumbis.", "La police gagne en soignant les zombies.", "La polizia vince curando tutti gli zombie." },
            ["No disponible en este mapa: cambia el mapa a MIRA HQ."] = new[] { "Not available here: change the map to MIRA HQ.", "Indisponível aqui: mude o mapa para MIRA HQ.", "Indisponible ici : choisissez MIRA HQ.", "Non disponibile: scegli la mappa MIRA HQ." },
            ["Modo cura activo: estas casillas no se usan en MIRA HQ."] = new[] { "Cure mode on: these boxes are unused on MIRA HQ.", "Modo cura ativo: estas caixas não valem em MIRA.", "Mode remède : cases ignorées sur MIRA HQ.", "Modalità cura: caselle ignorate su MIRA HQ." },
            ["Recargando cura"] = new[] { "Cure recharging", "Recarregando cura", "Recharge du remède", "Cura in ricarica" },
            ["Tienes la cura"] = new[] { "You have the cure", "Você tem a cura", "Vous avez le remède", "Hai la cura" },
            ["Cura en {0}s"] = new[] { "Cure in {0}s", "Cura em {0}s", "Remède dans {0}s", "Cura tra {0}s" },
            [" Modo campaña"] = new[] { " Campaign mode", " Modo campanha", " Mode campagne", " Modalità campagna" },
            ["Reiniciar campaña"] = new[] { "Restart campaign", "Reiniciar campanha", "Recommencer la campagne", "Ricomincia campagna" },
            ["La campaña decide cómo se gana en este capítulo."] = new[] { "The campaign sets how to win this chapter.", "A campanha define a vitória neste capítulo.", "La campagne fixe la victoire de ce chapitre.", "La campagna decide come si vince qui." },
            ["3 capítulos: Skeld, Polus y MIRA HQ."] = new[] { "3 chapters: Skeld, Polus and MIRA HQ.", "3 capítulos: Skeld, Polus e MIRA HQ.", "3 chapitres : Skeld, Polus et MIRA HQ.", "3 capitoli: Skeld, Polus e MIRA HQ." },
            ["Campaña terminada: policías {0}, zombies {1}."] = new[] { "Campaign over: police {0}, zombies {1}.", "Fim da campanha: polícia {0}, zumbis {1}.", "Campagne finie : police {0}, zombies {1}.", "Campagna finita: polizia {0}, zombie {1}." },
            ["Capítulo {0}/3: {1}."] = new[] { "Chapter {0}/3: {1}.", "Capítulo {0}/3: {1}.", "Chapitre {0}/3 : {1}.", "Capitolo {0}/3: {1}." },
            ["Capítulo {0}/3: cambia el mapa a {1}."] = new[] { "Chapter {0}/3: change the map to {1}.", "Capítulo {0}/3: mude o mapa para {1}.", "Chapitre {0}/3 : choisissez {1}.", "Capitolo {0}/3: scegli la mappa {1}." },
            ["CAPÍTULO 1, EL BROTE: el virus escapó en la nave."] = new[] { "CHAPTER 1, OUTBREAK: the virus got loose on the ship.", "CAPÍTULO 1, O SURTO: o vírus escapou na nave.", "CHAPITRE 1, L'ÉPIDÉMIE : le virus s'est échappé.", "CAPITOLO 1, IL FOCOLAIO: il virus è fuggito." },
            ["Policías: queden al menos uno sano hasta que acabe el tiempo."] = new[] { "Police: keep at least one healthy until time runs out.", "Polícia: ao menos um saudável até o tempo acabar.", "Police : un agent sain doit tenir jusqu'à la fin.", "Polizia: almeno uno sano fino allo scadere." },
            ["CAPÍTULO 2, EVACUACIÓN: el brote llegó a Polus."] = new[] { "CHAPTER 2, EVACUATION: the outbreak reached Polus.", "CAPÍTULO 2, EVACUAÇÃO: o surto chegou a Polus.", "CHAPITRE 2, ÉVACUATION : l'épidémie atteint Polus.", "CAPITOLO 2, EVACUAZIONE: il virus è su Polus." },
            ["Policías: estén en el Dropship cuando acabe el tiempo."] = new[] { "Police: be on the Dropship when time runs out.", "Polícia: estejam na Dropship quando o tempo acabar.", "Police : soyez au Dropship à la fin du temps.", "Polizia: siate sul Dropship allo scadere." },
            ["CAPÍTULO 3, LA CURA: la respuesta está en MIRA HQ."] = new[] { "CHAPTER 3, THE CURE: the answer is in MIRA HQ.", "CAPÍTULO 3, A CURA: a resposta está em MIRA HQ.", "CHAPITRE 3, LE REMÈDE : la réponse est à MIRA HQ.", "CAPITOLO 3, LA CURA: la risposta è a MIRA HQ." },
            ["Con la cura lista no te infectan. Recargando, sí."] = new[] { "With the cure ready you are immune. Not while recharging.", "Com a cura pronta você é imune. Recarregando, não.", "Remède prêt : immunisé. Pendant la recharge, non.", "Con la cura pronta sei immune. In ricarica no." },
            ["Policías ganan si no queda ningún zombie."] = new[] { "Police win if no zombies are left.", "A polícia vence se não restar zumbi.", "La police gagne s'il ne reste aucun zombie.", "La polizia vince se non restano zombie." },
            ["Policías {0}, zombies {1}. Sigue: {2}."] = new[] { "Police {0}, zombies {1}. Next: {2}.", "Polícia {0}, zumbis {1}. Próximo: {2}.", "Police {0}, zombies {1}. Ensuite : {2}.", "Polizia {0}, zombie {1}. Prossimo: {2}." },
            ["FIN: la humanidad se salva. Policías {0}, zombies {1}."] = new[] { "THE END: humanity is saved. Police {0}, zombies {1}.", "FIM: a humanidade se salva. Polícia {0}, zumbis {1}.", "FIN : l'humanité est sauvée. Police {0}, zombies {1}.", "FINE: l'umanità è salva. Polizia {0}, zombie {1}." },
            ["FIN: la infección triunfa. Policías {0}, zombies {1}."] = new[] { "THE END: the infection wins. Police {0}, zombies {1}.", "FIM: a infecção vence. Polícia {0}, zumbis {1}.", "FIN : l'infection l'emporte. Police {0}, zombies {1}.", "FINE: vince l'infezione. Polizia {0}, zombie {1}." },
            ["MODO ZOMBIE: todos son policías; en {0:0}s aparecen {1} zombie(s)."] = new[] { "ZOMBIE MODE: everyone is police; {1} zombie(s) appear in {0:0}s.", "MODO ZUMBI: todos são policiais; {1} zumbi(s) em {0:0}s.", "MODE ZOMBIE : tous policiers ; {1} zombie(s) dans {0:0}s.", "MODALITÀ ZOMBIE: tutti poliziotti; {1} zombie tra {0:0}s." },
            ["Si un zombie sigue cerca de ti {0:0.0}s, te infectas."] = new[] { "If a zombie stays near you for {0:0.0}s, you get infected.", "Se um zumbi ficar perto por {0:0.0}s, você é infectado.", "Un zombie près de vous {0:0.0}s vous infecte.", "Se uno zombie ti resta vicino {0:0.0}s, ti infetti." },
            ["Sin impostores, sabotajes, reuniones ni reportes."] = new[] { "No impostors, sabotage, meetings or reports.", "Sem impostores, sabotagem, reuniões ou denúncias.", "Ni imposteurs, sabotages, réunions ou signalements.", "Niente impostori, sabotaggi, riunioni o segnalazioni." },
            ["Sin reuniones ni reportes. No saboteen."] = new[] { "No meetings or reports. Please do not sabotage.", "Sem reuniões ou denúncias. Não sabotem.", "Ni réunions ni signalements. Pas de sabotage.", "Niente riunioni o segnalazioni. Non sabotate." },
            ["El 1er infectado vuelve a ser policía si infecta a alguien."] = new[] { "The 1st infected becomes police again by infecting someone.", "O 1º infectado volta a ser policial se infectar alguém.", "Le 1er infecté redevient policier s'il infecte quelqu'un.", "Il 1º infetto torna poliziotto se infetta qualcuno." },
            ["Todos usan conductos."] = new[] { "Everyone can vent.", "Todos usam dutos.", "Tous utilisent les conduits.", "Tutti usano le botole." },
            ["La mitad usa conductos."] = new[] { "Half of you can vent.", "Metade usa dutos.", "La moitié utilise les conduits.", "Metà usa le botole." },
            ["En Skeld se cierran puertas al azar."] = new[] { "Random doors close on Skeld.", "Na Skeld, portas fecham ao acaso.", "Sur Skeld, des portes se ferment au hasard.", "Su Skeld le porte si chiudono a caso." },
            ["Los zombies ven menos."] = new[] { "Zombies see less.", "Zumbis enxergam menos.", "Les zombies voient moins.", "Gli zombie vedono meno." },
            ["Duración: {0:0}s."] = new[] { "Duration: {0:0}s.", "Duração: {0:0}s.", "Durée : {0:0}s.", "Durata: {0:0}s." },
            ["completando tareas"] = new[] { "by finishing tasks", "completando tarefas", "en finissant les tâches", "completando i compiti" },
            ["con alguien en el Dropship al final"] = new[] { "with someone on the Dropship at the end", "com alguém na Dropship no final", "avec quelqu'un au Dropship à la fin", "con qualcuno sul Dropship alla fine" },
            ["aguantando el tiempo"] = new[] { "by surviving the timer", "sobrevivendo ao tempo", "en tenant jusqu'au bout", "resistendo fino alla fine" },
            [" o "] = new[] { " or ", " ou ", " ou ", " o " },
            ["Policías ganan {0}."] = new[] { "Police win {0}.", "Policiais vencem {0}.", "Les policiers gagnent {0}.", "I poliziotti vincono {0}." },
            ["Zombies ganan infectando a todos o si los policías fallan."] = new[] { "Zombies win by infecting all or if the police fail.", "Zumbis vencem infectando todos ou se a polícia falhar.", "Zombies gagnent s'ils infectent tout ou si la police échoue.", "Zombie vincono infettando tutti o se la polizia fallisce." },
            ["Zombies ganan infectando a todos o al acabarse el tiempo."] = new[] { "Zombies win by infecting all or when time runs out.", "Zumbis vencem infectando todos ou quando o tempo acabar.", "Zombies gagnent en infectant tout ou à la fin du temps.", "Zombie vincono infettando tutti o allo scadere del tempo." },
            ["Final: VICTORIA = policías, DERROTA = zombies."] = new[] { "End: VICTORY = police, DEFEAT = zombies.", "Fim: VITÓRIA = polícia, DERROTA = zumbis.", "Fin : VICTOIRE = police, DÉFAITE = zombies.", "Fine: VITTORIA = polizia, SCONFITTA = zombie." },
            ["El ganador real se anuncia por chat en la sala."] = new[] { "The real winner is announced in the lobby chat.", "O vencedor real é anunciado no chat da sala.", "Le vrai gagnant est annoncé dans le chat du salon.", "Il vero vincitore è annunciato nella chat." },
            ["[Infecta a un policía]"] = new[] { "[Infect a cop]", "[Infecte um policial]", "[Infecte un policier]", "[Infetta un poliziotto]" },
            ["[Infectando... ]"] = new[] { "[Infecting... ]", "[Infectando... ]", "[Infection... ]", "[Infettando... ]" },
            ["[Maldición usada]"] = new[] { "[Curse used]", "[Maldição usada]", "[Malédiction utilisée]", "[Maledizione usata]" },
            ["Infectado {0}s"] = new[] { "Infected {0}s", "Infectado {0}s", "Infecté {0}s", "Infetto {0}s" },
            ["todos los policías están infectados"] = new[] { "all police are infected", "todos os policiais estão infectados", "tous les policiers sont infectés", "tutti i poliziotti sono infetti" },
            [" Maldición del fantasma"] = new[] { " Ghost curse", " Maldição do fantasma", " Malédiction du fantôme", " Maledizione del fantasma" },
            ["Incubación: {0:0} s"] = new[] { "Incubation: {0:0} s", "Incubação: {0:0} s", "Incubation : {0:0} s", "Incubazione: {0:0} s" },
            ["Tiempo hasta que el maldito se transforma."] = new[] { "Time until the cursed player turns.", "Tempo até o amaldiçoado se transformar.", "Délai avant la transformation du maudit.", "Tempo prima che il maledetto si trasformi." },
            ["Un zombie muerto puede maldecir: transforma en {0:0}s."] = new[] { "A dead zombie can curse: you turn in {0:0}s.", "Zumbi morto pode amaldiçoar: vira em {0:0}s.", "Un zombie mort peut maudire : transformation en {0:0}s.", "Uno zombie morto può maledire: ti trasformi in {0:0}s." },
            [" Avisos agrupados"] = new[] { " Grouped notices", " Avisos agrupados", " Annonces groupées", " Avvisi raggruppati" },
            ["Todos reciben su aviso a la vez. Apágalo si hay expulsiones."] = new[] { "Everyone gets notices at once. Turn off if kicks occur.", "Todos recebem juntos. Desative se houver expulsões.", "Tous les reçoivent ensemble. Désactivez si expulsions.", "Tutti li ricevono insieme. Disattiva se ci sono espulsioni." },
            ["Contacto del fantasma: {0:0.0} s"] = new[] { "Ghost contact: {0:0.0} s", "Contato do fantasma: {0:0.0} s", "Contact du fantôme : {0:0.0} s", "Contatto del fantasma: {0:0.0} s" },
            ["Cuánto debe seguir cerca para maldecir."] = new[] { "How long it must stay close to curse.", "Quanto tempo precisa ficar perto.", "Durée de proximité pour maudire.", "Quanto deve restare vicino." },
            ["Maldecir"] = new[] { "Curse", "Amaldiçoar", "Maudire", "Maledici" },
            ["Maldecido: {0}"] = new[] { "Cursed: {0}", "Amaldiçoado: {0}", "Maudit : {0}", "Maledetto: {0}" },
            [" (incubando)"] = new[] { " (incubating)", " (incubando)", " (incubation)", " (incubazione)" },
            ["[Zombie en {0}s]"] = new[] { "[Zombie in {0}s]", "[Zumbi em {0}s]", "[Zombie dans {0}s]", "[Zombie tra {0}s]" },
            ["[Infecta y revive]"] = new[] { "[Infect to revive]", "[Infecte e reviva]", "[Infecte et reviens]", "[Infetta e rivivi]" },
            ["todos fueron infectados"] = new[] { "everyone got infected", "todos foram infectados", "tout le monde est infecté", "tutti infettati" },
            ["no quedan zombies"] = new[] { "no zombies left", "não restam zumbis", "plus de zombies", "nessuno zombie rimasto" },
            ["escaparon en el Dropship"] = new[] { "they escaped on the Dropship", "fugiram na Dropship", "évasion par le Dropship", "fuggiti sul Dropship" },
            ["nadie llegó al Dropship"] = new[] { "nobody reached the Dropship", "ninguém chegou à Dropship", "personne n'a atteint le Dropship", "nessuno ha raggiunto il Dropship" },
            ["se agotó el tiempo"] = new[] { "time ran out", "o tempo acabou", "temps écoulé", "tempo scaduto" },
            ["no terminaron a tiempo"] = new[] { "they did not finish in time", "não terminaram a tempo", "pas fini à temps", "non hanno finito in tempo" },
            ["completaron las tareas"] = new[] { "tasks completed", "tarefas concluídas", "tâches terminées", "compiti completati" },
            ["GANAN LOS ZOMBIES: "] = new[] { "ZOMBIES WIN: ", "ZUMBIS VENCEM: ", "LES ZOMBIES GAGNENT : ", "VINCONO GLI ZOMBIE: " },
            ["GANAN LOS SUPERVIVIENTES: "] = new[] { "SURVIVORS WIN: ", "SOBREVIVENTES VENCEM: ", "LES SURVIVANTS GAGNENT : ", "VINCONO I SUPERSTITI: " },
            ["sin elegir"] = new[] { "not chosen", "não escolhido", "non choisie", "non scelta" },
            ["Skeld invertido"] = new[] { "Reversed Skeld", "Skeld invertida", "Skeld inversé", "Skeld invertita" },
            ["otro"] = new[] { "other", "outro", "autre", "altro" },
            ["Zombie Infection v1.1 (mod no oficial, no afiliado a Innersloth)"] = new[] { "Zombie Infection v1.1 (unofficial mod, not affiliated with Innersloth)", "Zombie Infection v1.1 (mod não oficial, sem vínculo com a Innersloth)", "Zombie Infection v1.1 (mod non officiel, non affilié à Innersloth)", "Zombie Infection v1.1 (mod non ufficiale, non affiliata a Innersloth)" },
            ["MODO ZOMBIE  (F8 / Insert para cerrar)"] = new[] { "ZOMBIE MODE  (F8 / Insert to close)", "MODO ZUMBI  (F8 / Insert fecha)", "MODE ZOMBIE  (F8 / Insert : fermer)", "MODALITÀ ZOMBIE  (F8 / Insert chiude)" },
            [" Modo Zombie: ACTIVADO"] = new[] { " Zombie Mode: ON", " Modo Zumbi: ATIVADO", " Mode Zombie : ACTIVÉ", " Modalità Zombie: ATTIVA" },
            [" Modo Zombie: apagado"] = new[] { " Zombie Mode: off", " Modo Zumbi: desligado", " Mode Zombie : désactivé", " Modalità Zombie: spenta" },
            ["Modo desactivado"] = new[] { "Mode disabled", "Modo desativado", "Mode désactivé", "Modalità disattivata" },
            ["Modo activado"] = new[] { "Mode enabled", "Modo ativado", "Mode activé", "Modalità attivata" },
            ["Actívalo en la sala, antes de empezar"] = new[] { "Enable it in the lobby, before starting", "Ative na sala, antes de começar", "Activez-le au salon, avant de lancer", "Attivala nella sala, prima di iniziare" },
            ["Ronda: {0:0} s"] = new[] { "Round: {0:0} s", "Rodada: {0:0} s", "Manche : {0:0} s", "Turno: {0:0} s" },
            ["En mapa"] = new[] { "On map", "No mapa", "Sur la carte", "In mappa" },
            ["Creado por {0}"] = new[] { "Made by {0}", "Feito por {0}", "Créé par {0}", "Creato da {0}" },
            ["En la sala"] = new[] { "In lobby", "Na sala", "Au salon", "In sala" },
            ["Menú principal"] = new[] { "Main menu", "Menu principal", "Menu principal", "Menu principale" },
            ["Mapa: {0}"] = new[] { "Map: {0}", "Mapa: {0}", "Carte : {0}", "Mappa: {0}" },
            ["Zombies"] = new[] { "Zombies", "Zumbis", "Zombies", "Zombie" },
            ["Victoria"] = new[] { "Victory", "Vitória", "Victoire", "Vittoria" },
            ["Roles"] = new[] { "Roles", "Funções", "Rôles", "Ruoli" },
            ["Mapa"] = new[] { "Map", "Mapa", "Carte", "Mappa" },
            ["Ajustes"] = new[] { "Settings", "Ajustes", "Options", "Opzioni" },
            ["Jugadores"] = new[] { "Players", "Jogadores", "Joueurs", "Giocatori" },
            ["Duración de la ronda: {0:0} s"] = new[] { "Round length: {0:0} s", "Duração da rodada: {0:0} s", "Durée de la manche : {0:0} s", "Durata del turno: {0:0} s" },
            ["Tiempo desde que aparece el zombie."] = new[] { "Time from when the zombie appears.", "Tempo desde que o zumbi surge.", "Temps après l'apparition du zombie.", "Tempo dalla comparsa dello zombie." },
            ["Ventaja inicial: {0:0} s"] = new[] { "Head start: {0:0} s", "Vantagem inicial: {0:0} s", "Avance : {0:0} s", "Vantaggio iniziale: {0:0} s" },
            ["Cuánto tienen para huir antes del primer zombie."] = new[] { "Time to run before the first zombie.", "Tempo para fugir antes do 1º zumbi.", "Temps pour fuir avant le 1er zombie.", "Tempo per fuggire prima del 1º zombie." },
            ["Zombies iniciales: {0}"] = new[] { "Starting zombies: {0}", "Zumbis iniciais: {0}", "Zombies au départ : {0}", "Zombie iniziali: {0}" },
            ["Jugadores que se transforman al terminar la ventaja."] = new[] { "Players who turn when the head start ends.", "Jogadores transformados após a vantagem.", "Joueurs transformés après l'avance.", "Giocatori trasformati dopo il vantaggio." },
            [" Cuchillo"] = new[] { " Knife", " Faca", " Couteau", " Coltello" },
            ["Configuración recomendada aplicada"] = new[] { "Recommended settings applied", "Ajustes recomendados aplicados", "Réglages conseillés appliqués", "Impostazioni consigliate applicate" },
            ["Enviando reglas..."] = new[] { "Sending rules...", "Enviando regras...", "Envoi des règles...", "Invio regole..." },
            ["Enviar reglas al chat"] = new[] { "Send rules to chat", "Enviar regras no chat", "Envoyer les règles au chat", "Invia regole in chat" },
            ["Enviando reglas: espera antes de iniciar"] = new[] { "Sending rules: wait before starting", "Enviando regras: espere para iniciar", "Envoi des règles : attendez", "Invio regole: attendi prima di iniziare" },
            ["Detener prueba"] = new[] { "Stop test", "Parar teste", "Arrêter le test", "Ferma prova" },
            ["Iniciar prueba (Freeplay)"] = new[] { "Start test (Freeplay)", "Iniciar teste (Freeplay)", "Lancer le test (Freeplay)", "Avvia prova (Freeplay)" },
            ["Distancia de contagio: {0:0.0} m"] = new[] { "Infection distance: {0:0.0} m", "Distância de contágio: {0:0.0} m", "Distance de contagion : {0:0.0} m", "Distanza di contagio: {0:0.0} m" },
            ["Qué tan cerca debe estar el zombie."] = new[] { "How close the zombie must be.", "Quão perto o zumbi deve estar.", "À quelle distance doit être le zombie.", "Quanto deve essere vicino lo zombie." },
            ["Tiempo de contacto: {0:0.0} s"] = new[] { "Contact time: {0:0.0} s", "Tempo de contato: {0:0.0} s", "Temps de contact : {0:0.0} s", "Tempo di contatto: {0:0.0} s" },
            ["Cuánto debe durar esa cercanía."] = new[] { "How long they must stay close.", "Quanto tempo precisa ficar perto.", "Durée nécessaire à proximité.", "Quanto deve durare la vicinanza." },
            ["Velocidad zombie: {0:0.00}x"] = new[] { "Zombie speed: {0:0.00}x", "Velocidade zumbi: {0:0.00}x", "Vitesse zombie : {0:0.00}x", "Velocità zombie: {0:0.00}x" },
            [" Zombies con menos visión"] = new[] { " Zombies see less", " Zumbis com menos visão", " Zombies à vision réduite", " Zombie con meno visuale" },
            ["Ven un área más pequeña."] = new[] { "They see a smaller area.", "Enxergam uma área menor.", "Ils voient une zone plus petite.", "Vedono un'area più piccola." },
            ["Visión zombie: {0:0}%"] = new[] { "Zombie vision: {0:0}%", "Visão zumbi: {0:0}%", "Vision zombie : {0:0}%", "Visuale zombie: {0:0}%" },
            ["Solo se usa si la casilla está marcada."] = new[] { "Only used if the box is checked.", "Só vale com a caixa marcada.", "Utilisé si la case est cochée.", "Vale solo se la casella è attiva." },
            [" Segunda oportunidad"] = new[] { " Second chance", " Segunda chance", " Seconde chance", " Seconda possibilità" },
            ["El primer contagiado vuelve a ser policía si infecta a alguien."] = new[] { "First infected becomes police by infecting someone.", "O 1º infectado volta a policial se infectar alguém.", "Le 1er infecté redevient policier s'il infecte.", "Il 1º infetto torna poliziotto se infetta." },
            ["Cómo ganan los policías (se aplica en la próxima ronda):"] = new[] { "How police win (applies next round):", "Como a polícia vence (próxima rodada):", "Victoire de la police (prochaine manche) :", "Come vince la polizia (dal prossimo turno):" },
            [" Tareas"] = new[] { " Tasks", " Tarefas", " Tâches", " Compiti" },
            ["Los policías vivos completan todas las suyas."] = new[] { "Living police finish all their tasks.", "Policiais vivos completam todas as tarefas.", "Les policiers en vie finissent leurs tâches.", "I poliziotti vivi completano i compiti." },
            [" Aguantar el tiempo"] = new[] { " Survive the timer", " Sobreviver ao tempo", " Tenir jusqu'au bout", " Resistere al tempo" },
            ["Queda al menos un policía al llegar a 0."] = new[] { "At least one police left at 0.", "Resta ao menos um policial no 0.", "Au moins un policier reste à 0.", "Resta almeno un poliziotto a 0." },
            [" Extracción (solo Polus)"] = new[] { " Extraction (Polus only)", " Extração (só Polus)", " Extraction (Polus seul)", " Estrazione (solo Polus)" },
            ["Un policía debe estar en el Dropship al llegar a 0."] = new[] { "A police must be on the Dropship at 0.", "Um policial deve estar na Dropship no 0.", "Un policier doit être au Dropship à 0.", "Un poliziotto deve essere sul Dropship a 0." },
            ["No disponible en este mapa: cambia el mapa a Polus."] = new[] { "Not available here: change the map to Polus.", "Indisponível aqui: mude o mapa para Polus.", "Indisponible ici : choisissez Polus.", "Non disponibile: scegli la mappa Polus." },
            ["Radio del Dropship: {0:0.0} m"] = new[] { "Dropship radius: {0:0.0} m", "Raio da Dropship: {0:0.0} m", "Rayon du Dropship : {0:0.0} m", "Raggio del Dropship: {0:0.0} m" },
            ["Tamaño de la zona de escape."] = new[] { "Size of the escape zone.", "Tamanho da zona de fuga.", "Taille de la zone de fuite.", "Dimensione della zona di fuga." },
            ["Estás DENTRO de la zona"] = new[] { "You are INSIDE the zone", "Você está DENTRO da zona", "Vous êtes DANS la zone", "Sei DENTRO la zona" },
            ["Estás fuera de la zona"] = new[] { "You are outside the zone", "Você está fora da zona", "Vous êtes hors de la zone", "Sei fuori dalla zona" },
            ["En este mapa los policías ganarán aguantando el tiempo."] = new[] { "On this map police win by surviving the timer.", "Neste mapa a polícia vence sobrevivendo.", "Ici la police gagne en tenant jusqu'au bout.", "Qui la polizia vince resistendo al tempo." },
            ["Roles que se reparten al comenzar la partida:"] = new[] { "Roles assigned when the game starts:", "Funções dadas no início da partida:", "Rôles attribués au début :", "Ruoli assegnati a inizio partita:" },
            [" Todos tripulantes"] = new[] { " All crewmates", " Todos tripulantes", " Tous équipiers", " Tutti astronauti" },
            ["Sin impostores ni sabotajes. Final Victoria / Derrota."] = new[] { "No impostors or sabotage. Victory / Defeat ending.", "Sem impostores nem sabotagem. Vitória / Derrota.", "Sans imposteurs ni sabotage. Victoire / Défaite.", "Senza impostori né sabotaggi. Vittoria / Sconfitta." },
            [" Todos ingenieros"] = new[] { " All engineers", " Todos engenheiros", " Tous ingénieurs", " Tutti ingegneri" },
            ["Todos, zombies incluidos, pueden usar conductos."] = new[] { "Everyone, zombies included, can vent.", "Todos, até zumbis, podem usar dutos.", "Tous, zombies compris, peuvent ventiler.", "Tutti, zombie inclusi, usano le botole." },
            [" Mitad ingenieros, mitad tripulantes"] = new[] { " Half engineers, half crewmates", " Metade engenheiros, metade tripulantes", " Moitié ingénieurs, moitié équipiers", " Metà ingegneri, metà astronauti" },
            ["Se sortean. Con número impar hay un tripulante más."] = new[] { "Random. With odd numbers, one more crewmate.", "Sorteio. Se ímpar, há um tripulante a mais.", "Au sort. Si impair, un équipier de plus.", "A sorte. Se dispari, un astronauta in più." },
            [" Normal del juego"] = new[] { " Normal game", " Normal do jogo", " Jeu normal", " Gioco normale" },
            ["Con impostores. Úsalo si las otras opciones fallan."] = new[] { "With impostors. Use if other options fail.", "Com impostores. Use se as outras falharem.", "Avec imposteurs. Si le reste échoue.", "Con impostori. Usalo se il resto fallisce." },
            ["Roles: se aplican al iniciar"] = new[] { "Roles apply when the game starts", "Funções valem ao iniciar", "Rôles appliqués au lancement", "I ruoli valgono all'avvio" },
            [" Puertas aleatorias (solo Skeld)"] = new[] { " Random doors (Skeld only)", " Portas aleatórias (só Skeld)", " Portes aléatoires (Skeld seul)", " Porte casuali (solo Skeld)" },
            ["Cierra zonas al azar durante la ronda."] = new[] { "Closes random areas during the round.", "Fecha áreas ao acaso durante a rodada.", "Ferme des zones au hasard.", "Chiude zone a caso durante il turno." },
            ["No disponible en este mapa: cambia el mapa a Skeld."] = new[] { "Not available here: change the map to Skeld.", "Indisponível aqui: mude o mapa para Skeld.", "Indisponible ici : choisissez Skeld.", "Non disponibile: scegli la mappa Skeld." },
            ["Cerrar cada {0:0} s"] = new[] { "Close every {0:0} s", "Fechar a cada {0:0} s", "Fermer toutes les {0:0} s", "Chiudi ogni {0:0} s" },
            ["Tiempo entre un cierre y el siguiente."] = new[] { "Time between door closings.", "Tempo entre um fechamento e outro.", "Délai entre deux fermetures.", "Tempo tra una chiusura e l'altra." },
            ["Zonas a la vez: {0}"] = new[] { "Areas at once: {0}", "Áreas por vez: {0}", "Zones à la fois : {0}", "Zone alla volta: {0}" },
            ["Cuántas salas se cierran en cada turno."] = new[] { "How many rooms close each time.", "Quantas salas fecham por vez.", "Nombre de salles fermées à chaque fois.", "Quante stanze si chiudono ogni volta." },
            ["Perfiles: guardan tu configuración entre sesiones."] = new[] { "Profiles: keep your settings between sessions.", "Perfis: guardam seus ajustes.", "Profils : conservent vos réglages.", "Profili: salvano le impostazioni." },
            ["Perfil {0}"] = new[] { "Profile {0}", "Perfil {0}", "Profil {0}", "Profilo {0}" },
            [" (vacío)"] = new[] { " (empty)", " (vazio)", " (vide)", " (vuoto)" },
            ["Guardar"] = new[] { "Save", "Salvar", "Sauver", "Salva" },
            ["Cargar"] = new[] { "Load", "Carregar", "Charger", "Carica" },
            ["Perfil {0} guardado"] = new[] { "Profile {0} saved", "Perfil {0} salvo", "Profil {0} sauvegardé", "Profilo {0} salvato" },
            ["Perfil {0} cargado"] = new[] { "Profile {0} loaded", "Perfil {0} carregado", "Profil {0} chargé", "Profilo {0} caricato" },
            ["Envíos: cada {0:0.00} s"] = new[] { "Sending: every {0:0.00} s", "Envios: a cada {0:0.00} s", "Envois : toutes les {0:0.00} s", "Invii: ogni {0:0.00} s" },
            ["0.15 es lo normal. Súbelo si expulsa con mucha gente."] = new[] { "0.15 is normal. Raise it if big lobbies get kicked.", "0.15 é o normal. Aumente se houver expulsões.", "0.15 est normal. Augmentez en cas d'expulsions.", "0.15 è normale. Aumentalo se ci sono espulsioni." },
            ["Próximo alfa:"] = new[] { "Next alpha:", "Próximo alfa:", "Prochain alpha :", "Prossimo alfa:" },
            [" Aleatorio"] = new[] { " Random", " Aleatório", " Aléatoire", " Casuale" },
            [" Por turnos"] = new[] { " Take turns", " Por turnos", " Par tour", " A turno" },
            ["Entra a una sala o a Freeplay para ver jugadores."] = new[] { "Join a lobby or Freeplay to see players.", "Entre em uma sala ou Freeplay.", "Rejoignez un salon ou le Freeplay.", "Entra in una sala o in Freeplay." },
            [" (fantasma)"] = new[] { " (ghost)", " (fantasma)", " (fantôme)", " (fantasma)" },
            [" (zombie)"] = new[] { " (zombie)", " (zumbi)", " (zombie)", " (zombie)" },
            [" (policía)"] = new[] { " (police)", " (policial)", " (policier)", " (poliziotto)" },
            ["Infectar"] = new[] { "Infect", "Infetar", "Infecter", "Infetta" },
            ["Infectado: {0}"] = new[] { "Infected: {0}", "Infectado: {0}", "Infecté : {0}", "Infettato: {0}" },
            ["Curar"] = new[] { "Cure", "Curar", "Soigner", "Cura" },
            ["Curado: {0}"] = new[] { "Cured: {0}", "Curado: {0}", "Soigné : {0}", "Curato: {0}" },
            ["[¡Frenesí!]"] = new[] { "[Frenzy!]", "[Frenesi!]", "[Frénésie !]", "[Frenesia!]" },
            ["Por debajo de 1.00 hay frenesí al final."] = new[] { "Below 1.00 there is a final frenzy.", "Abaixo de 1.00 há frenesi no final.", "Sous 1.00, frénésie à la fin.", "Sotto 1.00 c’è frenesia finale." },
            ["Últimos {0:0}s: zombies igual de rápidos."] = new[] { "Last {0:0}s: zombies at full speed.", "Últimos {0:0}s: zumbis velozes.", "Dernières {0:0}s : zombies rapides.", "Ultimi {0:0}s: zombie veloci." },
            ["Cuchillos de un uso: {0}, al acabar las tareas."] = new[] { "Single-use knives: {0}, for finishing tasks.", "Facas de um uso: {0}, ao terminar tarefas.", "Couteaux à usage unique : {0}, après les tâches.", "Coltelli monouso: {0}, a compiti finiti." },
            ["Quien termina sus tareas puede matar a un zombie."] = new[] { "Finishing tasks lets you kill a zombie.", "Quem termina as tarefas pode matar um zumbi.", "Finir ses tâches permet de tuer un zombie.", "Chi finisce i compiti può uccidere uno zombie." },
            ["Un zombie muerto puede infectar, con incubación."] = new[] { "A dead zombie can infect, with incubation.", "Um zumbi morto pode infectar, com incubação.", "Un zombie mort peut infecter, avec incubation.", "Uno zombie morto può infettare, con incubazione." },
            ["Quédate {0:0}s en Área Médica para obtener la cura."] = new[] { "Stay {0:0}s in MedBay to get the cure.", "Fique {0:0}s na Enfermaria para a cura.", "Restez {0:0}s à l’infirmerie pour le remède.", "Resta {0:0}s in infermeria per la cura." },
            ["Acércate a un zombie para curarlo. La cura recarga {0:0}s."] = new[] { "Approach a zombie to cure it. Recharge: {0:0}s.", "Chegue perto de um zumbi para curar. Recarga: {0:0}s.", "Approchez un zombie pour le soigner. Recharge : {0:0}s.", "Avvicinati a uno zombie per curarlo. Ricarica: {0:0}s." },
            ["[Policía] "] = new[] { "[Police] ", "[Polícia] ", "[Police] ", "[Polizia] " },
            [" Chasquido de radio"] = new[] { " Radio click", " Clique de rádio", " Clic radio", " Clic radio" },
            ["Extracción en 5 s (Freeplay)"] = new[] { "Extraction in 5 s (Freeplay)", "Extração em 5 s (Freeplay)", "Extraction dans 5 s (Freeplay)", "Estrazione tra 5 s (Freeplay)" },
            ["Probar chasquido"] = new[] { "Test radio click", "Testar clique de rádio", "Tester le clic radio", "Prova il clic radio" },
            [" Oído fino (zombie)"] = new[] { " Keen hearing (zombie)", " Audição aguçada (zumbi)", " Ouïe fine (zombie)", " Udito fino (zombie)" },
            ["Probar oído fino"] = new[] { "Test keen hearing", "Testar audição aguçada", "Tester l’ouïe fine", "Prova l’udito fino" },
            ["[Capitán] "] = new[] { "[Captain] ", "[Capitão] ", "[Capitaine] ", "[Capitano] " },
            ["[Científico] "] = new[] { "[Scientist] ", "[Cientista] ", "[Scientifique] ", "[Scienziato] " },
            ["\"Alfa\" respeta los zombies configurados. Infectar, Curar y Maldecir: solo Freeplay."] = new[] { "\"Alpha\" follows the zombie limit. Infect, Cure, Curse: Freeplay only.", "\"Alfa\" respeita o limite. Infectar, curar, amaldiçoar: só Freeplay.", "\"Alpha\" suit la limite. Infecter, soigner, maudire : Freeplay.", "\"Alfa\" rispetta il limite. Infetta, cura, maledici: solo Freeplay." },
            ["Máximo de alfas: {0}"] = new[] { "Maximum alphas: {0}", "Máximo de alfas: {0}", "Alphas maximum : {0}", "Massimo di alfa: {0}" },
            ["Apagado: cambiar las reglas a mitad de ronda sería trampa."] = new[] { "Off: changing rules mid-round is cheating.", "Desligado: mudar regras na rodada é trapaça.", "Désactivé : changer en partie serait tricher.", "Spento: cambiare regole in turno è barare." },
            ["Infectar, Curar y Maldecir apagados: en online arruinan la partida."] = new[] { "Infect, Cure, Curse off: they ruin online games.", "Infectar, curar e amaldiçoar: desligados online.", "Infecter, soigner, maudire : coupés en ligne.", "Infetta, cura, maledici: spenti online." },
            ["Alfas {0}/{1}: límite alcanzado, desmarca uno para cambiar."] = new[] { "Alphas {0}/{1}: limit reached, untick one.", "Alfas {0}/{1}: no limite, desmarque um.", "Alphas {0}/{1} : limite atteinte, décochez-en un.", "Alfa {0}/{1}: limite raggiunto, togline uno." },
            ["Alfas marcados: {0}/{1}."] = new[] { "Alphas picked: {0}/{1}.", "Alfas marcados: {0}/{1}.", "Alphas choisis : {0}/{1}.", "Alfa scelti: {0}/{1}." },
            ["Cargar perfiles: apagado durante la ronda."] = new[] { "Load profiles: off mid-round.", "Carregar perfis: desligado durante a rodada.", "Charger un profil : désactivé en pleine manche.", "Carica profili: disattivato durante il turno." },
            ["Con estos jugadores serán {0}: nunca más de la mitad."] = new[] { "With these players: {0}, never over half.", "Com estes jogadores: {0}, nunca mais da metade.", "Avec ces joueurs : {0}, jamais plus de la moitié.", "Con questi giocatori: {0}, mai oltre la metà." },
            ["Cuchillo"] = new[] { "Knife", "Faca", "Couteau", "Coltello" },
            ["Nave {0}s"] = new[] { "Ship {0}s", "Nave {0}s", "Nef {0}s", "Nave {0}s" },
            ["¡Último!"] = new[] { "Last!", "Último!", "Dernier !", "Ultimo!" },
            [" Ocultar nombres"] = new[] { " Hide names", " Ocultar nomes", " Masquer les noms", " Nascondi i nomi" },
            ["Sin nombres hasta el final. Se aplica al iniciar."] = new[] { "No names until the end. Applies at start.", "Sem nomes até o fim. Vale ao iniciar.", "Sans noms jusqu’à la fin. Dès le début.", "Senza nomi fino alla fine. All’avvio." },
            [" Efectos visuales"] = new[] { " Visual effects", " Efeitos visuais", " Effets visuels", " Effetti visivi" },
            ["Espera a que el anfitrión inicie la partida."] = new[] { "Wait for the host to start.", "Espere o anfitrião iniciar.", "Attendez que l’hôte lance.", "Attendi che l’host avvii." },
            ["Eres zombie: acércate a un policía para contagiarlo."] = new[] { "You are a zombie: get close to infect a cop.", "Você é zumbi: chegue perto de um policial.", "Zombie : approchez un policier.", "Sei zombie: avvicinati a un poliziotto." },
            ["Eres policía: evita a los zombies y cumple el objetivo."] = new[] { "You are police: avoid zombies, do the goal.", "Você é policial: fuja e cumpra o objetivo.", "Policier : évitez les zombies.", "Sei poliziotto: evita gli zombie." },
            ["AYUDA (F1 para cerrar)"] = new[] { "HELP (F1 to close)", "AJUDA (F1 fecha)", "AIDE (F1 pour fermer)", "AIUTO (F1 chiude)" },
            ["Verde: zombie. Gris: Capitán. Blanco: Científico."] = new[] { "Green: zombie. Gray: Captain. White: Scientist.", "Verde: zumbi. Cinza: Capitão. Branco: Cientista.", "Vert : zombie. Gris : Capitaine. Blanc : Scientifique.", "Verde: zombie. Grigio: Capitano. Bianco: Scienziato." },
            ["no quedan jugadores suficientes"] = new[] { "not enough players left", "não há jogadores suficientes", "plus assez de joueurs", "non ci sono abbastanza giocatori" },
            ["Habilidades"] = new[] { "Abilities", "Poderes", "Pouvoirs", "Abilità" },
            ["Cuchillos por partida: {0}"] = new[] { "Knives per game: {0}", "Facas por partida: {0}", "Couteaux par partie : {0}", "Coltelli a partita: {0}" },
            ["Máximo a repartir, uno por jugador."] = new[] { "Maximum handed out, one per player.", "Máximo distribuído, um por jogador.", "Maximum distribué, un par joueur.", "Massimo distribuito, uno a testa." },
            ["Maldiciones por fantasma: {0}"] = new[] { "Curses per ghost: {0}", "Maldições por fantasma: {0}", "Malédictions par fantôme : {0}", "Maledizioni per fantasma: {0}" },
            ["Cuántas veces puede infectar cada zombie muerto."] = new[] { "Times each dead zombie can infect.", "Vezes que cada zumbi morto infecta.", "Infections possibles par zombie mort.", "Volte che ogni zombie morto infetta." },
            ["Inmunidad al revivir: {0:0} s"] = new[] { "Revive immunity: {0:0} s", "Imunidade ao reviver: {0:0} s", "Immunité au retour : {0:0} s", "Immunità al ritorno: {0:0} s" },
            ["Tiempo sin poder ser contagiado."] = new[] { "Time you cannot be infected.", "Tempo sem poder ser infectado.", "Durée sans risque d’infection.", "Tempo senza poter essere infettato." },
            ["Obtener la cura: {0:0} s"] = new[] { "Getting the cure: {0:0} s", "Obter a cura: {0:0} s", "Obtenir le remède : {0:0} s", "Ottenere la cura: {0:0} s" },
            ["Tiempo en Área Médica (modo cura)."] = new[] { "Time in MedBay (cure mode).", "Tempo na Enfermaria (modo cura).", "Temps à l’infirmerie (mode remède).", "Tempo in infermeria (modo cura)." },
            ["Recarga de la cura: {0:0} s"] = new[] { "Cure recharge: {0:0} s", "Recarga da cura: {0:0} s", "Recharge du remède : {0:0} s", "Ricarica della cura: {0:0} s" },
            ["Espera entre curaciones."] = new[] { "Wait between cures.", "Espera entre curas.", "Attente entre deux soins.", "Attesa tra due cure." },
            ["Frenesí final: {0:0} s"] = new[] { "Final frenzy: {0:0} s", "Frenesi final: {0:0} s", "Frénésie finale : {0:0} s", "Frenesia finale: {0:0} s" },
            ["Solo si los zombies van más lentos."] = new[] { "Only if zombies are slower.", "Só se os zumbis forem mais lentos.", "Seulement si les zombies sont lents.", "Solo se gli zombie sono più lenti." },
            [" Alfa"] = new[] { " Alpha", " Alfa", " Alpha", " Alfa" },
            ["Eres el primer zombie"] = new[] { "You are the first zombie", "Você é o primeiro zumbi", "Vous êtes le premier zombie", "Sei il primo zombie" },
            ["¡Apareció el primer zombie!"] = new[] { "The first zombie is here!", "O primeiro zumbi apareceu!", "Le premier zombie est là !", "È apparso il primo zombie!" },
            ["¡Eres el último policía!"] = new[] { "You are the last cop!", "Você é o último policial!", "Vous êtes le dernier policier !", "Sei l’ultimo poliziotto!" },
            ["¡Último minuto!"] = new[] { "Last minute!", "Último minuto!", "Dernière minute !", "Ultimo minuto!" },
            ["¡Ahora eres zombie!"] = new[] { "You are a zombie now!", "Agora você é um zumbi!", "Vous êtes un zombie !", "Ora sei uno zombie!" },
            ["¡Conseguiste un cuchillo!"] = new[] { "You got a knife!", "Você conseguiu uma faca!", "Vous avez un couteau !", "Hai un coltello!" },
            ["¡Tienes la cura!"] = new[] { "You have the cure!", "Você tem a cura!", "Vous avez le remède !", "Hai la cura!" },
            ["¡Volviste a ser policía!"] = new[] { "You are police again!", "Você voltou a ser policial!", "Vous redevenez policier !", "Sei di nuovo poliziotto!" },
            ["ZOMBIE"] = new[] { "ZOMBIE", "ZUMBI", "ZOMBIE", "ZOMBIE" },
            ["CAPITÁN"] = new[] { "CAPTAIN", "CAPITÃO", "CAPITAINE", "CAPITANO" },
            ["CIENTÍFICO"] = new[] { "SCIENTIST", "CIENTISTA", "SCIENTIFIQUE", "SCIENZIATO" },
            ["FANTASMA"] = new[] { "GHOST", "FANTASMA", "FANTÔME", "FANTASMA" },
            ["POLICÍA"] = new[] { "POLICE", "POLICIAL", "POLICIER", "POLIZIOTTO" },
            [" Panel en pantalla"] = new[] { " On-screen panel", " Painel na tela", " Panneau à l’écran", " Pannello a schermo" },
            ["Rol, tiempo y avisos. F3 lo muestra u oculta."] = new[] { "Role, time and alerts. F3 shows or hides it.", "Função, tempo e avisos. F3 mostra ou oculta.", "Rôle, temps et alertes. F3 affiche ou masque.", "Ruolo, tempo e avvisi. F3 mostra o nasconde." },
            ["Portador {0}s"] = new[] { "Carrier {0}s", "Portador {0}s", "Porteur {0}s", "Portatore {0}s" },
            ["Infección oculta: un portador parece policía y se transforma en {0:0}s."] = new[] { "Hidden infection: a carrier looks like police and turns in {0:0}s.", "Infecção oculta: um portador parece policial e se transforma em {0:0}s.", "Infection cachée : un porteur ressemble à un policier, mue en {0:0}s.", "Infezione nascosta: un portatore sembra un agente, muta tra {0:0}s." },
            ["Oculto"] = new[] { "Hidden", "Oculto", "Caché", "Nascosto" },
            [" Infección oculta"] = new[] { " Hidden infection", " Infecção oculta", " Infection cachée", " Infezione nascosta" },
            ["El primer zombie empieza como portador secreto."] = new[] { "The first zombie starts as a secret carrier.", "O primeiro zumbi começa como portador secreto.", "Le premier zombie commence comme porteur secret.", "Il primo zombie inizia come portatore segreto." },
            ["Sin aviso ni cuenta regresiva. El portador se ve como un policía."] = new[] { "No warning or countdown. The carrier looks like a police officer.", "Sem aviso nem contagem. O portador parece um policial.", "Ni alerte ni décompte. Le porteur ressemble à un policier.", "Nessun avviso né conto. Il portatore sembra un poliziotto." },
            ["Luego se transforma en un zombie normal."] = new[] { "Then they turn into a normal zombie.", "Depois vira um zumbi normal.", "Puis il devient un zombie normal.", "Poi diventa uno zombie normale." },
            ["Tiempo hasta que el infectado se transforma."] = new[] { "Time until the infected one turns.", "Tempo até o infectado se transformar.", "Délai avant que l’infecté se transforme.", "Tempo prima che l’infetto si trasformi." },
            ["Contacto oculto: {0:0.0} s"] = new[] { "Hidden contact: {0:0.0} s", "Contato oculto: {0:0.0} s", "Contact caché : {0:0.0} s", "Contatto nascosto: {0:0.0} s" },
            ["Contagias en {0}s"] = new[] { "Infect in {0}s", "Contagia em {0}s", "Contagion dans {0}s", "Contagi tra {0}s" },
            ["Tras una espera contagia sin límite; las víctimas incuban."] = new[] { "After a wait they infect without limit; victims incubate.", "Após uma espera contagia sem limite; as vítimas incubam.", "Après un délai il contamine sans limite ; les victimes incubent.", "Dopo un’attesa contagia senza limiti; le vittime incubano." },
            ["Tiempo como portador: {0:0} s"] = new[] { "Carrier time: {0:0} s", "Tempo como portador: {0:0} s", "Durée du porteur : {0:0} s", "Tempo da portatore: {0:0} s" },
            ["Total hasta transformarse, incluida la espera."] = new[] { "Total until turning, wait included.", "Total até se transformar, incluindo a espera.", "Total avant la mutation, délai inclus.", "Totale prima di mutare, attesa inclusa." },
            ["Espera para contagiar: {0:0} s"] = new[] { "Wait before infecting: {0:0} s", "Espera para contagiar: {0:0} s", "Délai avant contagion : {0:0} s", "Attesa prima di contagiare: {0:0} s" },
            ["Al inicio el portador aún no contagia."] = new[] { "At first the carrier cannot infect yet.", "No início o portador ainda não contagia.", "Au début, le porteur ne contamine pas encore.", "All’inizio il portatore non contagia ancora." },
            ["POLICÍAS"] = new[] { "POLICE", "POLICIAIS", "POLICIERS", "POLIZIOTTI" },
            ["ZOMBIES"] = new[] { "ZOMBIES", "ZUMBIS", "ZOMBIES", "ZOMBIE" },
            ["Infectando..."] = new[] { "Infecting...", "Infectando...", "Contamination...", "Infettando..." },
            ["Cuánto debe seguir cerca para infectar."] = new[] { "How long they must stay close to infect.", "Quanto tempo deve ficar perto para infectar.", "Durée de proximité pour contaminer.", "Quanto deve restare vicino per infettare." },
            ["Victoria Zombie"] = new[] { "Zombie Victory", "Vitória Zumbi", "Victoire Zombie", "Vittoria Zombie" },
            ["Victoria Policía"] = new[] { "Police Victory", "Vitória Policial", "Victoire Police", "Vittoria Polizia" },
            ["Gráficos"] = new[] { "Graphics", "Gráficos", "Graphismes", "Grafica" },
            ["Solo cambian tu pantalla."] = new[] { "These only change your screen.", "Mudam apenas a sua tela.", "Ne changent que votre écran.", "Cambiano solo il tuo schermo." },
            ["Apaga o enciende todo lo de abajo, menos el panel."] = new[] { "Turns everything below on or off, except the panel.", "Liga ou desliga tudo abaixo, menos o painel.", "Active ou désactive tout ci-dessous, sauf le panneau.", "Attiva o disattiva tutto qui sotto, tranne il pannello." },
            ["Personajes y sangre"] = new[] { "Characters and blood", "Personagens e sangue", "Personnages et sang", "Personaggi e sangue" },
            [" Etiquetas de color"] = new[] { " Colored tags", " Etiquetas coloridas", " Étiquettes colorées", " Etichette colorate" },
            [" Aura de zombie"] = new[] { " Zombie aura", " Aura de zumbi", " Aura de zombie", " Aura zombie" },
            [" Sangre"] = new[] { " Blood", " Sangue", " Sang", " Sangue" },
            [" Pisadas"] = new[] { " Footprints", " Pegadas", " Empreintes", " Impronte" },
            [" Sangre en el visor"] = new[] { " Blood on the visor", " Sangue no visor", " Sang sur la visière", " Sangue sul visore" },
            [" Tinte y pulso rojo"] = new[] { " Red tint and pulse", " Tom e pulso vermelho", " Teinte et pouls rouges", " Tinta e pulsazione rossa" },
            ["Ambiente"] = new[] { "Atmosphere", "Ambiente", "Ambiance", "Atmosfera" },
            [" Esporas flotantes"] = new[] { " Floating spores", " Esporos flutuantes", " Spores flottantes", " Spore fluttuanti" },
            [" Resplandor (bloom)"] = new[] { " Glow (bloom)", " Brilho (bloom)", " Halo lumineux (bloom)", " Bagliore (bloom)" },
            [" Gotas de lluvia"] = new[] { " Rain drops", " Gotas de chuva", " Gouttes de pluie", " Gocce di pioggia" },
            [" Bordes oscuros"] = new[] { " Dark edges", " Bordas escuras", " Bords sombres", " Bordi scuri" },
            [" Desenfoque de cámara"] = new[] { " Camera blur", " Desfoque de câmera", " Flou de caméra", " Sfocatura della camera" },
            ["¡Fuiste evacuado!"] = new[] { "You were evacuated!", "Você foi evacuado!", "Vous avez été évacué !", "Sei stato evacuato!" },
            ["EVACUACIÓN CONFIRMADA"] = new[] { "EVACUATION CONFIRMED", "EVACUAÇÃO CONFIRMADA", "ÉVACUATION CONFIRMÉE", "EVACUAZIONE CONFERMATA" },
            ["¡Evacuación completada!"] = new[] { "Evacuation complete!", "Evacuação concluída!", "Évacuation terminée !", "Evacuazione completata!" },
            [" Filtro VHS (grabación)"] = new[] { " VHS filter (recording)", " Filtro VHS (gravação)", " Filtre VHS (enregistrement)", " Filtro VHS (registrazione)" },
            ["Sal de la sala, activa el modo y créala de nuevo"] = new[] { "Leave, turn the mode on, then create the room again", "Saia, ative o modo e crie a sala de novo", "Quittez, activez le mode et recréez le salon", "Esci, attiva la modalità e ricrea la stanza" },
            ["Alcance del fantasma: {0:0.0} m"] = new[] { "Ghost range: {0:0.0} m", "Alcance do fantasma: {0:0.0} m", "Portée du fantôme : {0:0.0} m", "Portata del fantasma: {0:0.0} m" },
            ["Distancia a la que puede maldecir."] = new[] { "Distance at which it can curse.", "Distância em que pode amaldiçoar.", "Distance à laquelle il peut maudire.", "Distanza a cui può maledire." },
            ["DOM"] = new[] { "SUN", "DOM", "DIM", "DOM" },
            ["LUN"] = new[] { "MON", "SEG", "LUN", "LUN" },
            ["MAR"] = new[] { "TUE", "TER", "MAR", "MAR" },
            ["MIÉ"] = new[] { "WED", "QUA", "MER", "MER" },
            ["JUE"] = new[] { "THU", "QUI", "JEU", "GIO" },
            ["VIE"] = new[] { "FRI", "SEX", "VEN", "VEN" },
            ["SÁB"] = new[] { "SAT", "SÁB", "SAM", "SAB" },
            [" Niebla en Polus"] = new[] { " Fog on Polus", " Névoa em Polus", " Brume sur Polus", " Nebbia a Polus" },
            [" Filtro de color"] = new[] { " Color filter", " Filtro de cor", " Filtre de couleur", " Filtro colore" },
            [" Vaho al respirar"] = new[] { " Visible breath", " Vapor da respiração", " Buée de respiration", " Vapore del respiro" },
            [" Sangre en la cámara"] = new[] { " Blood on the camera", " Sangue na câmera", " Sang sur la caméra", " Sangue sulla telecamera" },
            [" Tormentas eléctricas"] = new[] { " Thunderstorms", " Tempestades", " Orages", " Temporali" },
            [" Destellos de rayos"] = new[] { " Lightning flashes", " Clarões de raios", " Éclairs lumineux", " Bagliori dei fulmini" },
            ["Ver evacuación (Freeplay)"] = new[] { "Preview evacuation (Freeplay)", "Ver evacuação (Freeplay)", "Voir l'évacuation (Freeplay)", "Vedi evacuazione (Freeplay)" },
            ["LOS ZOMBIES GANAN"] = new[] { "THE ZOMBIES WIN", "OS ZUMBIS VENCEM", "LES ZOMBIES GAGNENT", "VINCONO GLI ZOMBIE" },
            ["Ver victoria zombie (Freeplay)"] = new[] { "Preview zombie victory (Freeplay)", "Ver vitória zumbi (Freeplay)", "Voir la victoire zombie (Freeplay)", "Vedi vittoria zombie (Freeplay)" },
            ["Volumen del mod: {0}%"] = new[] { "Mod volume: {0}%", "Volume do mod: {0}%", "Volume du mod : {0}%", "Volume della mod: {0}%" },
            ["Solo afecta a los sonidos del mod."] = new[] { "Only affects the mod's sounds.", "Afeta só os sons do mod.", "N'affecte que les sons du mod.", "Riguarda solo i suoni della mod." },
            [" Forzar tormenta (Freeplay)"] = new[] { " Force storm (Freeplay)", " Forçar tempestade (Freeplay)", " Forcer l'orage (Freeplay)", " Forza temporale (Freeplay)" },
            [" Alarma del último minuto"] = new[] { " Last minute alarm", " Alarme do último minuto", " Alarme de la dernière minute", " Allarme dell’ultimo minuto" }
        };
    }
}
