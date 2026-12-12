using System.Collections.Generic;

namespace Coworkee.VisualStudio.Core
{
    /// <summary>The shell's own texts (info bars, the fallback panel) in the eight languages of Coworkee Studio; English when VS speaks another.</summary>
    public static class ShellTexts
    {
        public static readonly IReadOnlyList<string> Languages = new[] { "en", "de", "fr", "es", "it", "nl", "pl", "pt" };

        private static readonly Dictionary<string, string[]> Texts = new Dictionary<string, string[]>
        {
            ["CliMissing"] = new[]
            {
                "This is a Coworkee solution, but the Coworkee CLI is not installed.",
                "Das ist eine Coworkee-Solution, aber die Coworkee-CLI ist nicht installiert.",
                "C’est une solution Coworkee, mais la CLI Coworkee n’est pas installée.",
                "Es una solución de Coworkee, pero la CLI de Coworkee no está instalada.",
                "È una soluzione Coworkee, ma la CLI di Coworkee non è installata.",
                "Dit is een Coworkee-solution, maar de Coworkee-CLI is niet geïnstalleerd.",
                "To jest rozwiązanie Coworkee, ale Coworkee CLI nie jest zainstalowane.",
                "É uma solução Coworkee, mas a CLI do Coworkee não está instalada.",
            },
            ["CliTooOld"] = new[]
            {
                "Coworkee CLI {0} is installed; the Coworkee extension needs {1} or newer.",
                "Coworkee-CLI {0} ist installiert; die Coworkee-Erweiterung braucht {1} oder neuer.",
                "La CLI Coworkee {0} est installée ; l’extension Coworkee a besoin de la {1} ou plus récente.",
                "La CLI de Coworkee {0} está instalada; la extensión de Coworkee necesita la {1} o posterior.",
                "È installata la CLI di Coworkee {0}; l’estensione Coworkee richiede la {1} o successiva.",
                "Coworkee-CLI {0} is geïnstalleerd; de Coworkee-extensie heeft {1} of nieuwer nodig.",
                "Zainstalowane jest Coworkee CLI {0}; rozszerzenie Coworkee wymaga wersji {1} lub nowszej.",
                "A CLI do Coworkee {0} está instalada; a extensão Coworkee precisa da {1} ou mais recente.",
            },
            ["NoSdk"] = new[]
            {
                "The .NET SDK was not found. Coworkee needs it for its CLI.",
                "Das .NET SDK wurde nicht gefunden. Coworkee braucht es für seine CLI.",
                "Le SDK .NET est introuvable. Coworkee en a besoin pour sa CLI.",
                "No se encontró el SDK de .NET. Coworkee lo necesita para su CLI.",
                "L’SDK .NET non è stato trovato. Coworkee ne ha bisogno per la sua CLI.",
                "De .NET SDK is niet gevonden. Coworkee heeft die nodig voor zijn CLI.",
                "Nie znaleziono .NET SDK. Coworkee potrzebuje go do swojego CLI.",
                "O SDK do .NET não foi encontrado. O Coworkee precisa dele para a sua CLI.",
            },
            ["Install"] = new[]
            {
                "Install",
                "Installieren",
                "Installer",
                "Instalar",
                "Installa",
                "Installeren",
                "Zainstaluj",
                "Instalar",
            },
            ["Update"] = new[]
            {
                "Update",
                "Aktualisieren",
                "Mettre à jour",
                "Actualizar",
                "Aggiorna",
                "Bijwerken",
                "Zaktualizuj",
                "Atualizar",
            },
            ["DownloadSdk"] = new[]
            {
                "Download .NET",
                ".NET herunterladen",
                "Télécharger .NET",
                "Descargar .NET",
                "Scarica .NET",
                ".NET downloaden",
                "Pobierz .NET",
                "Transferir o .NET",
            },
            ["Installing"] = new[]
            {
                "Installing the Coworkee CLI…",
                "Die Coworkee-CLI wird installiert…",
                "Installation de la CLI Coworkee…",
                "Instalando la CLI de Coworkee…",
                "Installazione della CLI di Coworkee…",
                "De Coworkee-CLI wordt geïnstalleerd…",
                "Instalowanie Coworkee CLI…",
                "A instalar a CLI do Coworkee…",
            },
            ["InstallFailed"] = new[]
            {
                "The Coworkee CLI could not be installed. The Coworkee output shows why.",
                "Die Coworkee-CLI konnte nicht installiert werden. Die Coworkee-Ausgabe zeigt, warum.",
                "La CLI Coworkee n’a pas pu être installée. La sortie Coworkee indique pourquoi.",
                "No se pudo instalar la CLI de Coworkee. La salida de Coworkee muestra el motivo.",
                "Non è stato possibile installare la CLI di Coworkee. L’output di Coworkee mostra il motivo.",
                "De Coworkee-CLI kon niet worden geïnstalleerd. De Coworkee-uitvoer toont waarom.",
                "Nie udało się zainstalować Coworkee CLI. Dane wyjściowe Coworkee pokazują dlaczego.",
                "Não foi possível instalar a CLI do Coworkee. A saída do Coworkee mostra porquê.",
            },
            ["UpdateAvailable"] = new[]
            {
                "Coworkee {0} is available for this app.",
                "Coworkee {0} ist für diese App verfügbar.",
                "Coworkee {0} est disponible pour cette app.",
                "Coworkee {0} está disponible para esta app.",
                "Coworkee {0} è disponibile per questa app.",
                "Coworkee {0} is beschikbaar voor deze app.",
                "Coworkee {0} jest dostępne dla tej aplikacji.",
                "O Coworkee {0} está disponível para esta aplicação.",
            },
            ["OpenUpdate"] = new[]
            {
                "Show the update",
                "Update anzeigen",
                "Voir la mise à jour",
                "Ver la actualización",
                "Mostra l’aggiornamento",
                "Update tonen",
                "Pokaż aktualizację",
                "Ver a atualização",
            },
            ["HostStopped"] = new[]
            {
                "Coworkee stopped. Restart it, or look at its last messages below.",
                "Coworkee wurde beendet. Starte es neu oder sieh dir unten die letzten Meldungen an.",
                "Coworkee s’est arrêté. Redémarre-le ou regarde ses derniers messages ci-dessous.",
                "Coworkee se detuvo. Reinícialo o revisa sus últimos mensajes abajo.",
                "Coworkee si è fermato. Riavvialo o guarda i suoi ultimi messaggi qui sotto.",
                "Coworkee is gestopt. Start het opnieuw of bekijk hieronder de laatste meldingen.",
                "Coworkee zostało zatrzymane. Uruchom je ponownie lub sprawdź ostatnie komunikaty poniżej.",
                "O Coworkee parou. Reinicie-o ou veja as últimas mensagens abaixo.",
            },
            ["Restart"] = new[]
            {
                "Restart",
                "Neu starten",
                "Redémarrer",
                "Reiniciar",
                "Riavvia",
                "Opnieuw starten",
                "Uruchom ponownie",
                "Reiniciar",
            },
            ["OpenInBrowser"] = new[]
            {
                "Open in browser",
                "Im Browser öffnen",
                "Ouvrir dans le navigateur",
                "Abrir en el navegador",
                "Apri nel browser",
                "Openen in browser",
                "Otwórz w przeglądarce",
                "Abrir no navegador",
            },
            ["WebViewMissing"] = new[]
            {
                "The WebView2 runtime is missing or failed to start. Open Coworkee in the browser instead, or install the runtime from https://go.microsoft.com/fwlink/p/?LinkId=2124703.",
                "Die WebView2-Runtime fehlt oder startet nicht. Öffne Coworkee stattdessen im Browser oder installiere die Runtime von https://go.microsoft.com/fwlink/p/?LinkId=2124703.",
                "Le runtime WebView2 est absent ou n’a pas démarré. Ouvre plutôt Coworkee dans le navigateur, ou installe le runtime depuis https://go.microsoft.com/fwlink/p/?LinkId=2124703.",
                "Falta el runtime de WebView2 o no se pudo iniciar. Abre Coworkee en el navegador o instala el runtime desde https://go.microsoft.com/fwlink/p/?LinkId=2124703.",
                "Il runtime WebView2 manca o non si è avviato. Apri Coworkee nel browser oppure installa il runtime da https://go.microsoft.com/fwlink/p/?LinkId=2124703.",
                "De WebView2-runtime ontbreekt of start niet. Open Coworkee in de browser of installeer de runtime via https://go.microsoft.com/fwlink/p/?LinkId=2124703.",
                "Brak środowiska WebView2 lub nie udało się go uruchomić. Otwórz Coworkee w przeglądarce albo zainstaluj środowisko z https://go.microsoft.com/fwlink/p/?LinkId=2124703.",
                "O runtime do WebView2 não existe ou não arrancou. Abra o Coworkee no navegador ou instale o runtime a partir de https://go.microsoft.com/fwlink/p/?LinkId=2124703.",
            },
            ["Starting"] = new[]
            {
                "Starting Coworkee…",
                "Coworkee startet…",
                "Démarrage de Coworkee…",
                "Iniciando Coworkee…",
                "Avvio di Coworkee…",
                "Coworkee wordt gestart…",
                "Uruchamianie Coworkee…",
                "A iniciar o Coworkee…",
            },
            ["NoSolution"] = new[]
            {
                "Open a Coworkee solution to use this window.",
                "Öffne eine Coworkee-Solution, um dieses Fenster zu nutzen.",
                "Ouvre une solution Coworkee pour utiliser cette fenêtre.",
                "Abre una solución de Coworkee para usar esta ventana.",
                "Apri una soluzione Coworkee per usare questa finestra.",
                "Open een Coworkee-solution om dit venster te gebruiken.",
                "Otwórz rozwiązanie Coworkee, aby używać tego okna.",
                "Abra uma solução Coworkee para usar esta janela.",
            },
            ["Ready"] = new[]
            {
                "The Coworkee CLI is ready.",
                "Die Coworkee-CLI ist bereit.",
                "La CLI Coworkee est prête.",
                "La CLI de Coworkee está lista.",
                "La CLI di Coworkee è pronta.",
                "De Coworkee-CLI is klaar.",
                "Coworkee CLI jest gotowe.",
                "A CLI do Coworkee está pronta.",
            },
        };

        public static IEnumerable<string> Keys => Texts.Keys;

        /// <summary>The text in the two-letter language, else English; the key itself when it is unknown.</summary>
        public static string Get(string language, string key)
        {
            if (!Texts.TryGetValue(key, out var texts))
            {
                return key;
            }

            var index = -1;
            for (var i = 0; i < Languages.Count; i++)
            {
                if (string.Equals(Languages[i], language, System.StringComparison.OrdinalIgnoreCase))
                {
                    index = i;
                }
            }

            return texts[index < 0 ? 0 : index];
        }

        public static string Format(string language, string key, params object[] args) => string.Format(System.Globalization.CultureInfo.InvariantCulture, Get(language, key), args);
    }
}
