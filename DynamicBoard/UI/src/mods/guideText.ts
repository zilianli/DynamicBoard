// Keys match the language numbers in bindings.ts. Menu and step names come from the bar.
type Pair=[string,string];
type Walkthrough={
  topics:[string,string,string,string,string];
  start:(label:string)=>string;
  street:Pair;
  board:Pair;
  finish:string;
  edit:[string,string,string];
};

type Controls={
  keys:[string,string,string,string]; // left, right, wheel, current step
  mouse:[string,string,string,string]; // left, right, Esc, Undo
  rotate:Pair; // wheel, keyboard
  height:Pair; // wheel, keyboard
  depth:string;
  fold:string;
  toggle:string;
  settings:[string,string,string]; // signs, shadows, version
};
export const controls:Record<number,Controls>={
  1:{
    keys:["左键","右键","滚轮","点当前步骤"],
    mouse:["放下标牌，或点选标牌、站点或建筑","退一步，输入、拖动或移动时先取消","和右键一样，也能关闭说明","恢复到刚进入这一步时的状态"],
    rotate:["旋转 15°，按住 Ctrl 转 5°","旋转 15°，按住 Shift 转 5°"],
    height:["升降 20 cm，按住 Ctrl 调 5 cm","升降 20 cm，按住 Shift 调 5 cm"],
    depth:"贴墙前后 5 cm，按住 Shift 调 2 cm",
    fold:"收起或展开窗口，第 2 步没有窗口",toggle:"打开或关闭造标牌",
    settings:["标牌","投影","版本"]
  },
  2:{
    keys:["左鍵","右鍵","滾輪","點目前步驟"],
    mouse:["放置標牌，或點選標牌、站點或建築","退一步，輸入、拖曳或移動時先取消","和右鍵相同，也能關閉說明","還原到剛進入這一步時的狀態"],
    rotate:["旋轉 15°，按住 Ctrl 轉 5°","旋轉 15°，按住 Shift 轉 5°"],
    height:["升降 20 cm，按住 Ctrl 調 5 cm","升降 20 cm，按住 Shift 調 5 cm"],
    depth:"貼牆前後 5 cm，按住 Shift 調 2 cm",
    fold:"收合或展開視窗，步驟 2 沒有視窗",toggle:"開啟或關閉造標牌",
    settings:["標牌","投影","版本"]
  },
  3:{
    keys:["Left click","Right click","Wheel","Click current step"],
    mouse:["Place a sign or select a sign, stop or building","Go back. Cancel input, drag or move first","Same as right click. Also closes this guide","Restore the state at the start of this step"],
    rotate:["Rotate 15°, or 5° with Ctrl","Rotate 15°, or 5° with Shift"],
    height:["Raise or lower 20 cm, or 5 cm with Ctrl","Raise or lower 20 cm, or 5 cm with Shift"],
    depth:"Wall depth ±5 cm, or ±2 cm with Shift",
    fold:"Hide or show the window except in step 2",toggle:"Open or close Dynamic Boards",
    settings:["Signs","Shadows","Version"]
  },
  4:{
    keys:["Linksklick","Rechtsklick","Mausrad","Aktuellen Schritt"],
    mouse:["Schild setzen, Schild, Halt oder Gebäude wählen","Zurück. Zuerst Eingabe oder Bewegung abbrechen","Wie Rechtsklick, schließt auch die Hilfe","Stand vom Anfang des Schritts wiederherstellen"],
    rotate:["Um 15° drehen, mit Ctrl um 5°","Um 15° drehen, mit Shift um 5°"],
    height:["Höhe ±20 cm, mit Ctrl ±5 cm","Höhe ±20 cm, mit Shift ±5 cm"],
    depth:"Wandabstand ±5 cm, mit Shift ±2 cm",
    fold:"Fenster auf- oder zuklappen, außer in Schritt 2",toggle:"Dynamische Tafeln öffnen oder schließen",
    settings:["Schilder","Schatten","Version"]
  },
  5:{
    keys:["Clic gauche","Clic droit","Molette","Étape en cours"],
    mouse:["Placer ou choisir un panneau, un arrêt ou un bâtiment","Revenir. Annule d’abord la saisie ou le déplacement","Comme le clic droit, ferme aussi ce guide","Rétablir l’état au début de cette étape"],
    rotate:["Tourner de 15°, ou de 5° avec Ctrl","Tourner de 15°, ou de 5° avec Shift"],
    height:["Hauteur ±20 cm, ou ±5 cm avec Ctrl","Hauteur ±20 cm, ou ±5 cm avec Shift"],
    depth:"Écart au mur ±5 cm, ou ±2 cm avec Shift",
    fold:"Plier ou déplier la fenêtre sauf à l’étape 2",toggle:"Ouvrir ou fermer Panneaux dynamiques",
    settings:["Panneaux","Ombres","Version"]
  },
  6:{
    keys:["Clic sinistro","Clic destro","Rotellina","Passo corrente"],
    mouse:["Posa o scegli un cartello, una fermata o un edificio","Indietro. Annulla prima l’input o lo spostamento","Come il clic destro, chiude anche la guida","Ripristina lo stato iniziale di questo passo"],
    rotate:["Ruota di 15°, o di 5° con Ctrl","Ruota di 15°, o di 5° con Shift"],
    height:["Altezza ±20 cm, o ±5 cm con Ctrl","Altezza ±20 cm, o ±5 cm con Shift"],
    depth:"Distanza dal muro ±5 cm, o ±2 cm con Shift",
    fold:"Mostra o nasconde la finestra, tranne al passo 2",toggle:"Apri o chiudi Cartelli dinamici",
    settings:["Cartelli","Ombre","Versione"]
  },
  7:{
    keys:["Clic izquierdo","Clic derecho","Rueda","Paso actual"],
    mouse:["Coloca o elige un cartel, una parada o un edificio","Atrás. Cancela primero la entrada o el movimiento","Igual que el clic derecho. También cierra la guía","Vuelve al estado inicial de este paso"],
    rotate:["Gira 15°, o 5° con Ctrl","Gira 15°, o 5° con Shift"],
    height:["Altura ±20 cm, o ±5 cm con Ctrl","Altura ±20 cm, o ±5 cm con Shift"],
    depth:"Distancia a la pared ±5 cm, o ±2 cm con Shift",
    fold:"Muestra u oculta la ventana salvo en el paso 2",toggle:"Abre o cierra Carteles dinámicos",
    settings:["Carteles","Sombras","Versión"]
  },
  8:{
    keys:["Clique esquerdo","Clique direito","Roda","Passo atual"],
    mouse:["Coloca ou escolhe uma placa, parada ou edifício","Volta. Cancela a entrada ou o movimento primeiro","Como o clique direito, também fecha o guia","Restaura o estado do início deste passo"],
    rotate:["Gira 15°, ou 5° com Ctrl","Gira 15°, ou 5° com Shift"],
    height:["Altura ±20 cm, ou ±5 cm com Ctrl","Altura ±20 cm, ou ±5 cm com Shift"],
    depth:"Distância da parede ±5 cm, ou ±2 cm com Shift",
    fold:"Mostra ou oculta a janela, exceto no passo 2",toggle:"Abre ou fecha Placas dinâmicas",
    settings:["Placas","Sombras","Versão"]
  },
  9:{
    keys:["左クリック","右クリック","ホイール","現在の手順を押す"],
    mouse:["標識を置く、または標識、停留所、建物を選ぶ","1 つ戻る。入力中や移動中はまずキャンセル","右クリックと同じ。ガイドも閉じられます","この手順の開始時の状態に戻す"],
    rotate:["15° ずつ回転。Ctrl で 5°","15° ずつ回転。Shift で 5°"],
    height:["20 cm ずつ上下。Ctrl で 5 cm","20 cm ずつ上下。Shift で 5 cm"],
    depth:"壁との距離を 5 cm ずつ調整。Shift で 2 cm",
    fold:"ウィンドウを開閉。手順 2 は対象外",toggle:"ダイナミック標識の開閉",
    settings:["標識","影","バージョン"]
  },
  10:{
    keys:["왼쪽 클릭","오른쪽 클릭","휠","현재 단계 클릭"],
    mouse:["표지판 배치 또는 표지판, 정류장, 건물 선택","뒤로 이동. 입력, 드래그, 이동 중에는 먼저 취소","오른쪽 클릭과 동일하며 도움말도 닫음","이 단계를 시작할 때의 상태로 복원"],
    rotate:["15°씩 회전, Ctrl을 누르면 5°씩","15°씩 회전, Shift를 누르면 5°씩"],
    height:["높이 ±20 cm, Ctrl을 누르면 ±5 cm","높이 ±20 cm, Shift를 누르면 ±5 cm"],
    depth:"벽과의 거리 ±5 cm, Shift를 누르면 ±2 cm",
    fold:"2단계를 제외하고 창을 접거나 펼침",toggle:"동적 표지판 열기 또는 닫기",
    settings:["표지판","그림자","버전"]
  },
  11:{
    keys:["Lewy przycisk","Prawy przycisk","Kółko","Bieżący krok"],
    mouse:["Postaw lub wybierz znak, przystanek albo budynek","Wróć. Najpierw anuluj wpis lub przesuwanie","Jak prawy przycisk, zamyka też pomoc","Przywróć stan z początku tego kroku"],
    rotate:["Obróć o 15°, z Ctrl o 5°","Obróć o 15°, z Shift o 5°"],
    height:["Wysokość ±20 cm, z Ctrl ±5 cm","Wysokość ±20 cm, z Shift ±5 cm"],
    depth:"Odstęp od ściany ±5 cm, z Shift ±2 cm",
    fold:"Zwiń lub rozwiń okno, z wyjątkiem kroku 2",toggle:"Otwórz lub zamknij Dynamiczne tablice",
    settings:["Tablice","Cienie","Wersja"]
  },
  12:{
    keys:["Левая кнопка","Правая кнопка","Колесо","Текущий шаг"],
    mouse:["Поставить знак, выбрать знак, остановку или здание","Назад. Сначала отменяет ввод или перенос","Как правая кнопка, также закрывает справку","Вернуть состояние на начало шага"],
    rotate:["Поворот на 15°, с Ctrl на 5°","Поворот на 15°, с Shift на 5°"],
    height:["Высота ±20 cm, с Ctrl ±5 cm","Высота ±20 cm, с Shift ±5 cm"],
    depth:"Отступ от стены ±5 cm, с Shift ±2 cm",
    fold:"Свернуть или открыть окно, кроме шага 2",toggle:"Открыть или закрыть динамические табло",
    settings:["Знаки","Тени","Версия"]
  }
};
export const walkthrough:Record<number,Walkthrough>={
  1:{
    topics:["四步怎么做","鼠标和键盘","牌面和线路","注意事项","版本与设置"],
    start:type=>"点底条第 1 步，在小菜单里选「"+type+"」。",
    street:["先选外形，再点路边。开启吸附后，街牌会自动对齐道路。","挑预设，再点地图上的建筑，最多加 6 个目的地。"],
    board:["先选类别和尺寸，再点站台、墙面或地面。","挑预设，再点地图上的站点，线路会自动加上。"],
    finish:"拖箭头和圆环，或直接输入数值，然后点「完成标牌」。",
    edit:["点地图上的蓝色标记，选一块已有的牌。","改动会立即显示在左侧预览中。要挪动整块牌，点「移动」。","要微调位置就点第 4 步。无需调整时，第 3 步就能点「完成标牌」。"]
  },
  2:{
    topics:["四步怎麼做","滑鼠與鍵盤","牌面與路線","注意事項","版本與設定"],
    start:type=>"點底列第 1 步，在選單中選「"+type+"」。",
    street:["先選外形，再點路邊。開啟吸附後，街牌會自動對齊道路。","挑選預設，再點地圖上的建築，最多加 6 個目的地。"],
    board:["先選類別和尺寸，再點月台、牆面或地面。","挑選預設，再點地圖上的站點，路線會自動加入。"],
    finish:"拖曳箭頭和圓環，或直接輸入數值，再點「完成標牌」。",
    edit:["點地圖上的藍色標記，選一塊現有的標牌。","左側預覽會立即更新。要移動整塊標牌，點「移動」。","要微調位置就點第 4 步。無需調整時，第 3 步即可點「完成標牌」。"]
  },
  3:{
    topics:["Four steps","Mouse & keyboard","Signs & lines","Important notes","Version & settings"],
    start:type=>"Open step 1 on the bottom bar and choose “"+type+"”.",
    street:["Choose a shape, then click a roadside. Snap aligns the sign to the road.","Pick a preset, then click up to 6 buildings to add destinations."],
    board:["Choose a type and size, then click a platform, wall or the ground.","Pick a preset, then click a stop on the map to add its lines."],
    finish:"Drag the arrows and ring or enter values, then click Finish sign.",
    edit:["Click a blue marker to select an existing sign.","See changes in the preview. Click Move to relocate the sign.","Use step 4 for fine adjustments or click Finish sign in step 3."]
  },
  4:{
    topics:["Vier Schritte","Maus und Tastatur","Schilder und Linien","Hinweise","Version und Optionen"],
    start:type=>"Unten Schritt 1 öffnen und „"+type+"“ wählen.",
    street:["Form wählen und Straßenrand anklicken. Einrasten richtet das Schild aus.","Vorlage wählen und bis zu 6 Gebäude als Ziele anklicken."],
    board:["Typ und Größe wählen. Bahnsteig, Wand oder Boden anklicken.","Vorlage wählen. Haltestelle anklicken, um ihre Linien hinzuzufügen."],
    finish:"Pfeile und Ring ziehen oder Werte eingeben, dann „Schild fertig“ wählen.",
    edit:["Eine blaue Markierung auf der Karte anklicken.","Die Vorschau folgt den Änderungen. Zum Versetzen „Verschieben“ wählen.","In Schritt 4 die Position anpassen oder in Schritt 3 „Schild fertig“ wählen."]
  },
  5:{
    topics:["Quatre étapes","Souris et clavier","Panneaux et lignes","Précautions","Version et réglages"],
    start:type=>"En bas, ouvrez l’étape 1 et choisissez « "+type+" ».",
    street:["Choisissez la forme et cliquez au bord de la route. L’aimant aligne le panneau.","Choisissez un modèle, puis cliquez sur 6 bâtiments au plus."],
    board:["Choisissez le type et la taille. Cliquez sur un quai, un mur ou le sol.","Choisissez un modèle, puis cliquez sur un arrêt pour ajouter ses lignes."],
    finish:"Faites glisser les flèches et l’anneau ou entrez les valeurs, puis terminez.",
    edit:["Cliquez sur un repère bleu de la carte pour choisir un panneau.","L’aperçu se met à jour. Utilisez Déplacer pour changer d’emplacement.","Ajustez la position à l’étape 4 ou cliquez sur Terminer dès l’étape 3."]
  },
  6:{
    topics:["Quattro passaggi","Mouse e tastiera","Cartelli e linee","Avvertenze","Versione e opzioni"],
    start:type=>"Apri il passaggio 1 in basso e scegli «"+type+"».",
    street:["Scegli la forma e fai clic a bordo strada. L’aggancio allinea il cartello.","Scegli un modello e fai clic su un massimo di 6 edifici come mete."],
    board:["Scegli tipo e dimensioni, poi fai clic su banchina, muro o terreno.","Scegli un modello e fai clic su una fermata per aggiungere le sue linee."],
    finish:"Trascina le frecce e l’anello o inserisci i valori, poi completa il cartello.",
    edit:["Fai clic su un indicatore blu per scegliere un cartello.","L’anteprima si aggiorna subito. Usa Sposta per riposizionare il cartello.","Regola la posizione al passo 4 oppure completa il cartello al passo 3."]
  },
  7:{
    topics:["Cuatro pasos","Ratón y teclado","Carteles y líneas","Avisos","Versión y ajustes"],
    start:type=>"Abre el paso 1 en la barra inferior y elige «"+type+"».",
    street:["Elige la forma y haz clic al borde de la vía. El ajuste alinea el cartel.","Elige un diseño y pulsa hasta 6 edificios para añadir destinos."],
    board:["Elige tipo y tamaño. Haz clic en un andén, una pared o el suelo.","Elige un diseño y pulsa una parada en el mapa para añadir sus líneas."],
    finish:"Arrastra las flechas y el aro o introduce valores. Pulsa Terminar cartel.",
    edit:["Pulsa un marcador azul del mapa para elegir un cartel.","La vista previa se actualiza al instante. Pulsa Mover para trasladar el cartel.","Ajusta la posición en el paso 4 o pulsa Terminar cartel en el paso 3."]
  },
  8:{
    topics:["Quatro passos","Mouse e teclado","Placas e linhas","Avisos","Versão e ajustes"],
    start:type=>"Abra o passo 1 na barra inferior e escolha “"+type+"”.",
    street:["Escolha a forma e clique na beira da via. O encaixe alinha a placa.","Escolha um modelo e clique em até 6 edifícios para adicionar destinos."],
    board:["Escolha tipo e tamanho. Clique numa plataforma, parede ou no chão.","Escolha um modelo e clique numa parada para adicionar as linhas."],
    finish:"Arraste as setas e o anel ou insira os valores. Clique em Concluir placa.",
    edit:["Clique num marcador azul do mapa para escolher uma placa.","A prévia muda na hora. Clique em Mover para mudar o local.","Ajuste a posição no passo 4 ou clique em Concluir placa no passo 3."]
  },
  9:{
    topics:["4 つの手順","マウスとキーボード","標識と路線","注意事項","バージョンと設定"],
    start:type=>"下のバーの手順 1 を開き、「"+type+"」を選びます。",
    street:["形を選び、道端をクリック。スナップを使うと道路に沿って配置できます。","プリセットを選び、地図の建物をクリック。目的地は最大 6 か所です。"],
    board:["種類とサイズを選び、ホーム、壁、地面のいずれかをクリックします。","プリセットを選び、地図の停留所をクリックすると路線が追加されます。"],
    finish:"矢印とリングをドラッグするか数値を入力し、「看板を完成」を押します。",
    edit:["地図の青い印をクリックして標識を選びます。","左のプレビューに変更が反映されます。場所を変えるには「移動」を押します。","位置の微調整は手順 4 へ。不要なら手順 3 で「看板を完成」を押します。"]
  },
  10:{
    topics:["4단계 사용법","마우스와 키보드","표지판과 노선","주의 사항","버전 및 설정"],
    start:type=>"하단 막대의 1단계 메뉴에서 ‘"+type+"’ 항목을 선택하세요.",
    street:["모양을 고르고 길가를 클릭하세요. 스냅을 켜면 도로에 맞춰집니다.","프리셋을 고르고 건물을 클릭해 목적지를 최대 6곳까지 추가하세요."],
    board:["종류와 크기를 고르고 승강장, 벽 또는 지면을 클릭하세요.","프리셋을 고르고 지도에서 정류장을 클릭하면 노선이 추가됩니다."],
    finish:"화살표와 고리를 끌거나 값을 입력한 뒤 ‘표지판 완성’을 누르세요.",
    edit:["지도에서 파란색 표시를 클릭해 기존 표지판을 고르세요.","왼쪽 미리보기가 즉시 바뀝니다. 다른 곳으로 옮기려면 ‘이동’을 누르세요.","위치는 4단계에서 조정하세요. 그대로 두려면 3단계에서 완성해도 됩니다."]
  },
  11:{
    topics:["Cztery kroki","Mysz i klawiatura","Tablice i linie","Ważne uwagi","Wersja i ustawienia"],
    start:type=>"Otwórz krok 1 na dolnym pasku i wybierz „"+type+"”.",
    street:["Wybierz kształt i kliknij pobocze. Przyciąganie wyrówna znak do drogi.","Wybierz wzór i kliknij do 6 budynków, by dodać cele."],
    board:["Wybierz typ i rozmiar, a potem kliknij peron, ścianę lub podłoże.","Wybierz wzór i kliknij przystanek na mapie, by dodać jego linie."],
    finish:"Przeciągnij strzałki i pierścień lub wpisz wartości, a potem kliknij Zakończ.",
    edit:["Kliknij niebieski znacznik na mapie, by wybrać tablicę.","Podgląd od razu pokaże zmiany. Aby zmienić miejsce, kliknij Przenieś.","Dostosuj pozycję w kroku 4 lub kliknij Zakończ już w kroku 3."]
  },
  12:{
    topics:["Четыре шага","Мышь и клавиатура","Табло и маршруты","Важно","Версия и настройки"],
    start:type=>"Откройте шаг 1 на нижней панели и выберите «"+type+"».",
    street:["Выберите форму и нажмите у дороги. Привязка выровняет знак.","Выберите шаблон и укажите до 6 зданий на карте."],
    board:["Выберите тип и размер. Нажмите на платформу, стену или землю.","Выберите шаблон и нажмите на остановку, чтобы добавить линии."],
    finish:"Тяните стрелки и кольцо или введите значения. Нажмите «Готово».",
    edit:["Нажмите на синюю метку на карте, чтобы выбрать знак.","Слева сразу видны изменения. Чтобы перенести знак, нажмите «Перенести».","Уточните положение на шаге 4 или нажмите «Готово» уже на шаге 3."]
  }
};

type Reference={
  signs:[Pair,Pair,Pair,Pair,Pair,Pair];
  warnings:[Pair,Pair,Pair,Pair];
};
export const reference:Record<number,Reference>={
  1:{
    signs:[
      ["街牌","一根立柱最多指向 6 个目的地，自动计算距离。"],
      ["竖版 / 立式","自带支架，放在站台或人行道上。"],
      ["贴墙 / 吊装","贴在墙面，或挂在顶棚下。贴墙没有支架。"],
      ["站台预设","突出下一班车、前后站和换乘线路。"],
      ["门厅预设","一张表列出多条线路，适合站厅。"],
      ["自动预设","按绑定的站点自动选择版式。"]
    ],
    warnings:[
      ["标牌存在城市存档里","先备份存档。没装模组时读档再保存，标牌会永久丢失。"],
      ["不要换回旧版再保存","旧版模组读不了新数据。"],
      ["图片和字体不在存档里","换电脑时，把 ModsData/DynamicBoard 一起复制。"],
      ["大城市建议手动选站点","「附近」会反复扫描站点，城市越大越费性能。"]
    ]
  },
  2:{
    signs:[
      ["街牌","一根立柱最多指向 6 個目的地，自動計算距離。"],
      ["直式 / 立式","附有支架，放在月台或人行道上。"],
      ["壁掛 / 吊掛","貼在牆面，或掛在天花板下。壁掛沒有支架。"],
      ["月台預設","顯示下一班車、前後站和轉乘路線。"],
      ["大廳預設","以表格列出多條路線，適合車站大廳。"],
      ["自動預設","依綁定的站點自動選擇版面。"]
    ],
    warnings:[
      ["標牌存放在城市存檔中","先備份存檔。未安裝模組時讀取再儲存，標牌會永久消失。"],
      ["不要換回舊版再儲存","舊版模組無法讀取新資料。"],
      ["圖片和字型不在存檔裡","換電腦時，請一併複製 ModsData/DynamicBoard。"],
      ["大城市建議手動選站點","「附近」會反覆掃描站點，城市越大越影響效能。"]
    ]
  },
  3:{
    signs:[
      ["Street signs","One post points to up to 6 destinations. Distances are automatic."],
      ["Totem / standing","Built-in supports for platforms and sidewalks."],
      ["Wall / hanging","Mount on a wall without supports or hang from a ceiling."],
      ["Platform preset","Next service, adjacent stops and transfers."],
      ["Hall preset","Lists several lines in a table."],
      ["Auto preset","Chooses a layout for the linked stops."]
    ],
    warnings:[
      ["Signs are part of the city save","Back up your city. Loading and saving without the mod permanently removes all signs."],
      ["Avoid saving with an older version","Older versions cannot read the new data."],
      ["Images and fonts are local","Copy ModsData/DynamicBoard when moving to another computer."],
      ["In large cities, select stops manually","Nearby scans stops repeatedly. This takes more time in larger cities."]
    ]
  },
  4:{
    signs:[
      ["Wegweiser","Bis zu 6 Ziele pro Mast. Entfernungen werden berechnet."],
      ["Hochformat / Stand","Mit Stützen für Bahnsteige oder Gehwege."],
      ["Wand / Decke","An der Wand ohne Stützen oder von der Decke abgehängt."],
      ["Bahnsteigvorlage","Nächste Fahrt, Nachbarhalte und Umstiege."],
      ["Hallenvorlage","Mehrere Linien in einer Tabelle."],
      ["Automatische Vorlage","Wählt das Layout nach Haltestellen."]
    ],
    warnings:[
      ["Schilder gehören zum Spielstand","Erst eine Sicherung anlegen. Laden und Speichern ohne die Mod löscht alle Schilder dauerhaft."],
      ["Nicht mit einer älteren Version speichern","Ältere Versionen können die neuen Daten nicht lesen."],
      ["Bilder und Schriften liegen lokal","Bei einem PC-Wechsel auch ModsData/DynamicBoard kopieren."],
      ["In Großstädten Haltestellen manuell wählen","Die Umgebungssuche prüft ständig die Haltestellen. Das kostet in großen Städten mehr Leistung."]
    ]
  },
  5:{
    signs:[
      ["Poteau indicateur","Jusqu’à 6 destinations par poteau. Les distances sont calculées."],
      ["Totem / sur pied","Supports intégrés pour les quais et trottoirs."],
      ["Mur / plafond","Au mur sans pied ou suspendu au plafond."],
      ["Modèle de quai","Prochain départ, arrêts voisins et correspondances."],
      ["Modèle de hall","Plusieurs lignes dans un tableau."],
      ["Modèle auto","La disposition suit les arrêts liés."]
    ],
    warnings:[
      ["Les panneaux sont enregistrés avec la ville","Faites une copie. Charger puis sauvegarder sans le mod supprime définitivement les panneaux."],
      ["Évitez de sauvegarder avec une ancienne version","Les anciennes versions ne lisent pas les nouvelles données."],
      ["Les images et les polices restent sur votre PC","Si vous changez de PC, copiez aussi ModsData/DynamicBoard."],
      ["Dans une grande ville, choisissez les arrêts à la main","La recherche de proximité analyse les arrêts à répétition et ralentit les grandes villes."]
    ]
  },
  6:{
    signs:[
      ["Segnaletica stradale","Fino a 6 mete per palo. Le distanze si calcolano da sole."],
      ["Totem / su piedistallo","Sostegni inclusi per banchine o marciapiedi."],
      ["A parete / sospeso","Sulla parete senza sostegno o appeso al soffitto."],
      ["Modello banchina","Prossima corsa, fermate vicine e cambi."],
      ["Modello atrio","Più linee in una sola tabella."],
      ["Modello automatico","La disposizione segue le fermate collegate."]
    ],
    warnings:[
      ["I cartelli fanno parte del salvataggio","Fai una copia. Caricare e salvare senza la mod elimina i cartelli per sempre."],
      ["Non salvare con una versione precedente","Le vecchie versioni non leggono i nuovi dati."],
      ["Immagini e caratteri restano sul PC","Se cambi PC, copia anche ModsData/DynamicBoard."],
      ["Nelle grandi città scegli le fermate a mano","La ricerca nelle vicinanze controlla spesso le fermate e rallenta le città più grandi."]
    ]
  },
  7:{
    signs:[
      ["Señal de calle","Hasta 6 destinos por poste. Las distancias se calculan solas."],
      ["Vertical / de pie","Con soportes para andenes o aceras."],
      ["Pared / techo","Se fija a la pared sin soporte o cuelga del techo."],
      ["Diseño de andén","Próxima salida, paradas cercanas y enlaces."],
      ["Diseño de vestíbulo","Varias líneas en una sola tabla."],
      ["Diseño automático","Se adapta a las paradas vinculadas."]
    ],
    warnings:[
      ["Los carteles se guardan con la ciudad","Haz una copia. Cargar y guardar sin el mod elimina los carteles para siempre."],
      ["Evita guardar con versiones anteriores","Las versiones antiguas no pueden leer los nuevos datos."],
      ["Las imágenes y fuentes se guardan en tu equipo","Al cambiar de equipo, copia también ModsData/DynamicBoard."],
      ["Elige las paradas a mano en ciudades grandes","La búsqueda de paradas cercanas se repite y consume más recursos en ciudades grandes."]
    ]
  },
  8:{
    signs:[
      ["Placa de rua","Até 6 destinos por poste. As distâncias são calculadas."],
      ["Vertical / de pé","Suporte próprio para plataformas e calçadas."],
      ["Parede / suspensa","Fixe na parede sem suporte ou pendure no teto."],
      ["Modelo de plataforma","Próxima viagem, paradas vizinhas e conexões."],
      ["Modelo de saguão","Várias linhas numa só tabela."],
      ["Modelo automático","O formato segue as paradas vinculadas."]
    ],
    warnings:[
      ["As placas ficam no arquivo da cidade","Faça uma cópia. Abrir e salvar a cidade sem o mod apaga as placas para sempre."],
      ["Evite salvar com uma versão anterior","Versões antigas não conseguem ler os novos dados."],
      ["Imagens e fontes ficam no computador","Ao mudar de computador, copie também ModsData/DynamicBoard."],
      ["Em cidades grandes, escolha as paradas à mão","A busca por paradas próximas se repete e consome mais recursos em cidades grandes."]
    ]
  },
  9:{
    signs:[
      ["道しるべ","支柱 1 本に目的地を最大 6 か所表示。距離は自動計算。"],
      ["縦型 / 自立式","支柱付き。ホームや歩道に設置できます。"],
      ["壁付け / 吊り下げ","壁や天井に設置します。壁付けには支柱がありません。"],
      ["ホーム用","次の便、前後の駅、乗換路線を表示。"],
      ["コンコース用","複数の路線を一覧で表示。"],
      ["自動","登録した停留所に合わせて配置を選択。"]
    ],
    warnings:[
      ["標識は都市データに保存されます","先にバックアップを取ってください。MOD を外して読み込み、保存すると標識は完全に消えます。"],
      ["旧版に戻して保存しないでください","旧版では新しいデータを読み込めません。"],
      ["画像とフォントは別に保存されます","PC を替えるときは ModsData/DynamicBoard もコピーしてください。"],
      ["大都市では手動で停留所を選択","周辺検索は停留所を繰り返し調べるので、都市が大きいほど負荷が増えます。"]
    ]
  },
  10:{
    signs:[
      ["이정표","기둥 하나에 목적지 최대 6곳을 표시하고 거리를 자동으로 계산합니다."],
      ["세로형 / 독립형","받침대가 있어 승강장이나 보도에 세울 수 있습니다."],
      ["벽걸이 / 천장형","벽에 붙이거나 천장에 답니다. 벽걸이에는 받침대가 없습니다."],
      ["승강장 프리셋","다음 차편, 앞뒤 정류장과 환승 노선을 표시합니다."],
      ["대합실 프리셋","여러 노선을 한 표에 표시합니다."],
      ["자동 프리셋","연결한 정류장에 맞춰 배치를 고릅니다."]
    ],
    warnings:[
      ["표지판은 도시와 함께 저장됩니다","먼저 백업하세요. 모드 없이 도시를 불러와 저장하면 표지판이 영구히 사라집니다."],
      ["이전 버전으로 돌아가 저장하지 마세요","이전 버전은 새 데이터를 읽지 못합니다."],
      ["이미지와 글꼴은 별도 파일입니다","컴퓨터를 바꿀 때 ModsData/DynamicBoard 폴더도 복사하세요."],
      ["대도시에서는 정류장을 직접 고르세요","주변 검색은 정류장을 반복해서 확인하므로 도시가 클수록 부하가 커집니다."]
    ]
  },
  11:{
    signs:[
      ["Drogowskaz","Do 6 celów na słupek. Odległość liczy się automatycznie."],
      ["Pionowa / stojąca","Ma podpory, ustaw ją na peronie lub chodniku."],
      ["Ścienna / wisząca","Na ścianie bez podpór lub pod sufitem."],
      ["Wzór peronowy","Następny kurs, sąsiednie przystanki i przesiadki."],
      ["Wzór do hali","Kilka linii w jednej tabeli."],
      ["Wzór automatyczny","Układ zależy od wybranych przystanków."]
    ],
    warnings:[
      ["Tablice są częścią zapisu miasta","Zrób kopię. Wczytanie i zapisanie miasta bez moda trwale usuwa tablice."],
      ["Nie zapisuj przy użyciu starszej wersji","Starsza wersja moda nie odczyta nowych danych."],
      ["Obrazy i czcionki są poza zapisem","Przy zmianie komputera skopiuj także ModsData/DynamicBoard."],
      ["W dużych miastach wybieraj przystanki ręcznie","Wyszukiwanie w pobliżu często skanuje przystanki. Im większe miasto, tym większe obciążenie."]
    ]
  },
  12:{
    signs:[
      ["Указатель","До 6 целей на столб. Расстояния считаются автоматически."],
      ["Стела / на стойках","С опорами для платформы или тротуара."],
      ["На стене / подвесное","На стене без опор или под потолком."],
      ["Для платформы","Ближайший рейс, соседние остановки и пересадки."],
      ["Для зала","Несколько линий в одной таблице."],
      ["Автовыбор","Вид зависит от выбранных остановок."]
    ],
    warnings:[
      ["Знаки хранятся в сохранении города","Сделайте копию. Если загрузить город без мода и сохранить его, знаки исчезнут навсегда."],
      ["Не сохраняйте город со старой версией мода","Старые версии не читают новые данные."],
      ["Изображения и шрифты хранятся отдельно","При смене компьютера скопируйте и папку ModsData/DynamicBoard."],
      ["В больших городах выбирайте остановки вручную","Поиск поблизости постоянно проверяет остановки. Чем больше город, тем выше нагрузка."]
    ]
  }
};
