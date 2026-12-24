using System;
using System.Collections.Generic;

namespace DynamicBoard.Core
{
    /// <summary>The languages Cities: Skylines II ships. Values are saved in SignStyleData.TextFlags (bits 2..5): never renumber.</summary>
    public enum BoardLanguage : byte
    {
        Auto = 0, ChineseSimplified = 1, ChineseTraditional = 2, English = 3, German = 4, French = 5, Italian = 6,
        Spanish = 7, Portuguese = 8, Japanese = 9, Korean = 10, Polish = 11, Russian = 12
    }

    /// <summary>
    /// Text the mod itself puts on a board. Keys are the Simplified Chinese source strings, so an unknown
    /// or player-written text simply comes back unchanged. Lookups only happen while a face is baked.
    /// </summary>
    public static class BoardText
    {
        public const int LanguageCount = 12;
        public const int LanguageShift = 2;
        public const int StyleFlagsMask = 3;

        public static BoardLanguage GameLanguage { get; private set; } = BoardLanguage.ChineseSimplified;
        /// <summary>Changes whenever boards that follow the game language must be baked again.</summary>
        public static int Generation { get; private set; }

        public static void SetGameLocale(string localeId)
        {
            var next = FromLocale(localeId);
            if (next == GameLanguage) return;
            GameLanguage = next;
            Generation++;
        }

        public static BoardLanguage FromLocale(string id)
        {
            if (string.IsNullOrEmpty(id)) return BoardLanguage.English;
            string s = id.ToLowerInvariant();
            if (s.StartsWith("zh"))
                return s.Contains("hant") || s.EndsWith("tw") || s.EndsWith("hk")
                    ? BoardLanguage.ChineseTraditional : BoardLanguage.ChineseSimplified;
            switch (s.Length >= 2 ? s.Substring(0, 2) : s)
            {
                case "de": return BoardLanguage.German;
                case "fr": return BoardLanguage.French;
                case "it": return BoardLanguage.Italian;
                case "es": return BoardLanguage.Spanish;
                case "pt": return BoardLanguage.Portuguese;
                case "ja": return BoardLanguage.Japanese;
                case "ko": return BoardLanguage.Korean;
                case "pl": return BoardLanguage.Polish;
                case "ru": return BoardLanguage.Russian;
                default: return BoardLanguage.English;
            }
        }

        public static byte PackFlags(int styleFlags, int language) =>
            (byte)((styleFlags & StyleFlagsMask) | ((language < 0 || language > LanguageCount ? 0 : language) << LanguageShift));

        public static byte NormalizeFlags(int flags) => PackFlags(flags, (flags >> LanguageShift) & 15);

        public static BoardLanguage Resolve(int textFlags)
        {
            int saved = (textFlags >> LanguageShift) & 15;
            return saved == 0 || saved > LanguageCount ? GameLanguage : (BoardLanguage)saved;
        }

        public static string Get(string key, BoardLanguage language)
        {
            if (string.IsNullOrEmpty(key) || language <= BoardLanguage.ChineseSimplified) return key;
            return s_Table.TryGetValue(key, out var row) ? row[(int)language - 2] : key;
        }

        private static bool Cjk(BoardLanguage l) => l <= BoardLanguage.ChineseTraditional || l == BoardLanguage.Japanese;
        public static string Colon(BoardLanguage language) => Cjk(language) ? "：" : ": ";

        /// <summary>
        /// Translates the connective words of a generated route title and keeps stop names as they are.
        /// Never call it for a title written by the player.
        /// </summary>
        public static string Route(string title, BoardLanguage language)
        {
            if (string.IsNullOrEmpty(title) || language <= BoardLanguage.ChineseSimplified) return title;
            const string loop = "（环线）", to = "开往 ", ring = "环线 · 经 ";
            if (title.EndsWith(loop, StringComparison.Ordinal))
            {
                string name = title.Substring(0, title.Length - loop.Length), word = Get("环线", language);
                return Cjk(language) ? name + "（" + word + "）" : name + " (" + word + ")";
            }
            if (title.StartsWith(to, StringComparison.Ordinal))
                return Get("开往", language) + " " + title.Substring(to.Length);
            if (title.StartsWith(ring, StringComparison.Ordinal))
            {
                string rest = title.Substring(ring.Length);
                int far = rest.LastIndexOf(" 往 ", StringComparison.Ordinal);
                string via = Get("环线", language) + " · " + Get("经", language) + " ";
                return far < 0 ? via + rest
                    : via + rest.Substring(0, far) + " → " + rest.Substring(far + 3);
            }
            foreach (string kind in s_Kinds)
            {
                string source = kind + "线路";
                if (title == source) return Get(kind, language) + (Cjk(language) ? "" : " ") + Get("线路", language);
                if (title.StartsWith(kind + " ", StringComparison.Ordinal))
                    return Get(kind, language) + title.Substring(kind.Length);
            }
            return title;
        }

        private static readonly string[] s_Kinds = { "火车", "地铁", "电车", "公交", "交通" };

        // zh-HANT, en, de, fr, it, es, pt, ja, ko, pl, ru
        private static readonly Dictionary<string, string[]> s_Table = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["正在上下客"] = new[] { "正在上下客", "Boarding", "Einstieg", "À quai", "In sosta", "Embarcando", "Embarque", "乗車中", "승차 중", "Na przystanku", "Посадка" },
            ["即将进站"] = new[] { "即將進站", "Arriving", "Einfahrt", "À l'approche", "In arrivo", "Llegando", "Chegando", "まもなく到着", "곧 도착", "Wjeżdża", "Прибывает" },
            ["已出站"] = new[] { "已出站", "Departed", "Abgefahren", "Parti", "Partito", "Ha salido", "Partiu", "発車済み", "출발함", "Odjechał", "Отправлен" },
            ["运行中"] = new[] { "行駛中", "En route", "Unterwegs", "En route", "In viaggio", "En camino", "A caminho", "運行中", "운행 중", "W trasie", "В пути" },
            ["暂无班次"] = new[] { "暫無班次", "No service", "Kein Verkehr", "Pas de service", "Nessuna corsa", "Sin servicio", "Sem serviço", "運行なし", "운행 없음", "Brak kursów", "Нет рейсов" },
            ["上下客"] = new[] { "上下客", "Boarding", "Einstieg", "À quai", "In sosta", "Embarque", "Embarque", "乗車中", "승차 중", "Postój", "Посадка" },
            ["将进站"] = new[] { "將進站", "Arriving", "Einfahrt", "Approche", "In arrivo", "Llegando", "Chegando", "到着", "도착", "Wjeżdża", "Прибыв." },
            ["无班次"] = new[] { "無班次", "None", "Keine", "Aucun", "Nessuna", "Ninguno", "Nenhum", "なし", "없음", "Brak", "Нет" },
            ["开往"] = new[] { "開往", "To", "Nach", "Vers", "Per", "A", "Para", "行先", "행선지", "Do", "До" },
            ["经"] = new[] { "經", "via", "über", "via", "via", "vía", "via", "経由", "경유", "przez", "через" },
            ["环线"] = new[] { "環線", "loop", "Ring", "boucle", "circolare", "circular", "circular", "環状線", "순환", "okrężna", "кольцо" },
            ["下一站"] = new[] { "下一站", "Next", "Nächster Halt", "Prochain arrêt", "Prossima", "Próxima", "Próxima", "次は", "다음 역", "Następny", "Следующая" },
            ["上一站"] = new[] { "上一站", "Previous", "Letzter Halt", "Arrêt précédent", "Precedente", "Anterior", "Anterior", "前の駅", "이전 역", "Poprzedni", "Предыдущая" },
            ["上站"] = new[] { "上站", "Prev", "Zuvor", "Préc.", "Prec.", "Ant.", "Ant.", "前", "이전", "Poprz.", "Пред." },
            ["下站"] = new[] { "下站", "Next", "Nächster", "Proch.", "Pross.", "Próx.", "Próx.", "次", "다음", "Nast.", "След." },
            ["本站"] = new[] { "本站", "This stop", "Dieser Halt", "Cet arrêt", "Questa fermata", "Esta parada", "Esta parada", "当駅", "현재 역", "Ten przystanek", "Эта станция" },
            ["等候"] = new[] { "等候", "Waiting", "Wartend", "Attente", "Attesa", "Espera", "Espera", "待ち", "대기", "Czeka", "Ждут" },
            ["线路"] = new[] { "路線", "Line", "Linie", "Ligne", "Linea", "Línea", "Linha", "路線", "노선", "Linia", "Линия" },
            ["终点站"] = new[] { "終點站", "Destination", "Ziel", "Destination", "Destinazione", "Destino", "Destino", "行先", "행선지", "Kierunek", "Назначение" },
            ["状态"] = new[] { "狀態", "Status", "Status", "État", "Stato", "Estado", "Estado", "状況", "상태", "Status", "Статус" },
            ["出发信息"] = new[] { "出發資訊", "Departures", "Abfahrt", "Départs", "Partenze", "Salidas", "Partidas", "発車案内", "출발 안내", "Odjazdy", "Отправление" },
            ["下一班"] = new[] { "下一班", "Next service", "Nächste Fahrt", "Prochain départ", "Prossima corsa", "Próximo servicio", "Próximo serviço", "次の便", "다음 편", "Najbliższy kurs", "Ближайший рейс" },
            ["后续线路"] = new[] { "後續路線", "More departures", "Weitere Abfahrten", "Départs suivants", "Partenze successive", "Más salidas", "Próximas partidas", "その他の発車", "다른 출발", "Kolejne odjazdy", "Другие рейсы" },
            ["本站换乘"] = new[] { "本站轉乘", "Transfers", "Umsteigen", "Correspondances", "Interscambio", "Transbordos", "Baldeações", "乗り換え", "환승", "Przesiadki", "Пересадки" },
            ["温馨提示"] = new[] { "溫馨提示", "Notice", "Hinweis", "Info", "Avviso", "Aviso", "Aviso", "お知らせ", "안내", "Komunikat", "Внимание" },
            ["待绑定站点"] = new[] { "待綁定站點", "Select a stop", "Haltestelle wählen", "Choisir un arrêt", "Scegli una fermata", "Elige una parada", "Escolha uma parada", "駅を選択", "정류장 선택", "Wybierz przystanek", "Выберите остановку" },
            ["附近站点"] = new[] { "附近站點", "Nearby stops", "Haltestellen in der Nähe", "Arrêts à proximité", "Fermate vicine", "Paradas cercanas", "Paradas próximas", "近くの駅", "주변 정류장", "Pobliskie przystanki", "Ближайшие остановки" },
            ["已选站点"] = new[] { "已選站點", "Selected stops", "Ausgewählte Halte", "Arrêts choisis", "Fermate scelte", "Paradas elegidas", "Paradas escolhidas", "選択した駅", "선택한 정류장", "Wybrane przystanki", "Выбранные остановки" },
            ["动态信息板"] = new[] { "動態資訊板", "Dynamic board", "Dynamische Anzeige", "Panneau dynamique", "Tabellone dinamico", "Panel dinámico", "Painel dinâmico", "ダイナミック案内板", "동적 안내판", "Tablica dynamiczna", "Динамическое табло" },
            ["城市公告"] = new[] { "城市公告", "City news", "Stadtinfo", "Infos ville", "Notizie città", "Avisos", "Avisos", "市からのお知らせ", "도시 소식", "Komunikaty", "Новости города" },
            ["未命名建筑"] = new[] { "未命名建築", "Unnamed building", "Unbenanntes Gebäude", "Bâtiment sans nom", "Edificio senza nome", "Edificio sin nombre", "Edifício sem nome", "名称未設定", "이름 없는 건물", "Budynek bez nazwy", "Без названия" },
            ["目标超出 1km"] = new[] { "目標超出 1km", "Target over 1 km", "Ziel über 1 km", "Cible à plus de 1 km", "Oltre 1 km", "A más de 1 km", "A mais de 1 km", "1km 超", "1km 초과", "Cel ponad 1 km", "Дальше 1 км" },
            ["选择目标建筑"] = new[] { "選擇目標建築", "Pick a building", "Gebäude wählen", "Choisir un bâtiment", "Scegli un edificio", "Elige un edificio", "Escolha um edifício", "建物を選択", "건물 선택", "Wybierz budynek", "Выберите здание" },
            ["火车"] = new[] { "火車", "Train", "Bahn", "Train", "Treno", "Tren", "Trem", "鉄道", "기차", "Pociąg", "Поезд" },
            ["地铁"] = new[] { "地鐵", "Metro", "U-Bahn", "Métro", "Metro", "Metro", "Metrô", "地下鉄", "지하철", "Metro", "Метро" },
            ["有轨电车"] = new[] { "輕軌電車", "Tram", "Straßenbahn", "Tramway", "Tram", "Tranvía", "Bonde", "路面電車", "트램", "Tramwaj", "Трамвай" },
            ["电车"] = new[] { "電車", "Tram", "Tram", "Tram", "Tram", "Tranvía", "Bonde", "路面電車", "트램", "Tramwaj", "Трамвай" },
            ["公交"] = new[] { "公車", "Bus", "Bus", "Bus", "Autobus", "Autobús", "Ônibus", "バス", "버스", "Autobus", "Автобус" },
            ["交通"] = new[] { "交通", "Transit", "ÖPNV", "Transport", "Trasporti", "Transporte", "Transporte", "交通", "교통", "Transport", "Транспорт" },
            ["铁路换乘"] = new[] { "鐵路轉乘", "Rail interchange", "Bahnknoten", "Pôle ferroviaire", "Nodo ferroviario", "Intercambio ferroviario", "Integração ferroviária", "鉄道乗換駅", "철도 환승", "Węzeł kolejowy", "Ж/д узел" },
            ["公交 · 电车"] = new[] { "公車 · 電車", "Bus · Tram", "Bus · Tram", "Bus · Tram", "Bus · Tram", "Bus · Tranvía", "Ônibus · Bonde", "バス · 路面電車", "버스 · 트램", "Autobus · Tramwaj", "Автобус · Трамвай" },
            ["综合换乘"] = new[] { "綜合轉乘", "Interchange", "Umsteigeknoten", "Pôle d'échanges", "Interscambio", "Intercambiador", "Integração", "総合駅", "종합 환승", "Węzeł przesiadkowy", "Пересадочный узел" },
            ["本站暂无停靠线路"] = new[] { "本站暫無停靠路線", "No lines serve this stop", "Keine Linien an diesem Halt", "Aucune ligne à cet arrêt", "Nessuna linea a questa fermata", "Ninguna línea en esta parada", "Nenhuma linha nesta parada", "この駅に停車する路線はありません", "정차하는 노선이 없습니다", "Brak linii na tym przystanku", "Здесь нет линий" },
            ["附近无匹配站点，请检查交通类型"] = new[] { "附近無符合站點，請檢查交通類型", "No matching stops nearby. Check transit types", "Kein passender Halt. Verkehrsmittel prüfen", "Aucun arrêt correspondant. Vérifiez les modes", "Nessuna fermata adatta. Controlla i mezzi", "Sin paradas válidas. Revisa los transportes", "Sem paradas válidas. Verifique os transportes", "該当する駅がありません。交通種別を確認", "일치하는 정류장 없음. 교통 유형 확인", "Brak pasujących przystanków. Sprawdź typy", "Нет подходящих остановок. Проверьте типы" },
            ["已选站点无匹配站台，请检查交通类型"] = new[] { "已選站點無符合月台，請檢查交通類型", "No matching platform. Check transit types", "Kein passender Bahnsteig. Verkehrsmittel prüfen", "Aucun quai correspondant. Vérifiez les modes", "Nessun binario adatto. Controlla i mezzi", "Sin andén válido. Revisa los transportes", "Sem plataforma válida. Verifique os transportes", "該当するホームがありません。交通種別を確認", "일치하는 승강장 없음. 교통 유형 확인", "Brak pasującego peronu. Sprawdź typy", "Нет подходящей платформы. Проверьте типы" },
            ["请选择车站或站台"] = new[] { "請選擇車站或月台", "Select a station or platform", "Station oder Bahnsteig wählen", "Choisissez une gare ou un quai", "Scegli una stazione o un binario", "Elige una estación o un andén", "Escolha uma estação ou plataforma", "駅またはホームを選択", "역 또는 승강장을 선택하세요", "Wybierz stację lub peron", "Выберите станцию или платформу" },
            ["请依次排队候车 · 注意站台安全"] = new[] { "請依序排隊候車 · 注意月台安全", "Please queue for boarding · Mind the platform edge", "Bitte der Reihe nach einsteigen · Vorsicht an der Bahnsteigkante", "Merci de patienter en file · Attention à la bordure du quai", "Attendere in fila · Attenzione al bordo della banchina", "Espere en fila · Cuidado con el borde del andén", "Aguarde na fila · Cuidado com a borda da plataforma", "整列してお待ちください · ホームの端にご注意ください", "줄을 서서 기다려 주세요 · 승강장 안전에 유의하세요", "Prosimy czekać w kolejce · Uwaga na krawędź peronu", "Соблюдайте очередь · Осторожно у края платформы" },
            ["夜间专线|末班车请留意站内广播"] = new[] { "夜間專線|末班車請留意站內廣播", "Night service|Listen for last-train announcements", "Nachtverkehr|Achten Sie auf Durchsagen", "Service de nuit|Écoutez les annonces", "Servizio notturno|Ascoltate gli annunci", "Servicio nocturno|Atención a los avisos", "Serviço noturno|Atenção aos avisos", "深夜便|終電は構内放送にご注意ください", "심야 운행|막차 안내 방송에 유의하세요", "Kursy nocne|Słuchaj zapowiedzi", "Ночные рейсы|Слушайте объявления" },
        };

        internal static IEnumerable<KeyValuePair<string, string[]>> Entries => s_Table;
    }
}
