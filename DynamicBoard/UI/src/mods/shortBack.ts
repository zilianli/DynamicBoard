// 126 rem labels. The long instruction remains available in Help and in the title.
const keys=["close","tostep1","tostep2","tostep3","dropmove","reselect","canceldrag","help"];
const labels:Record<number,string[]>={
  3:["RMB","Close","Menu","Place again","Step 3","Cancel move","Other sign","Cancel drag","Close help"],
  4:["RMT","Schließen","Menü","Neu setzen","Schritt 3","Abbrechen","Schildwahl","Abbrechen","Hilfe zu"],
  5:["Clic D","Fermer","Menu","Replacer","Étape 3","Annuler","Autre signe","Annuler","Fermer aide"],
  6:["Dx","Chiudi","Menu","Riposiziona","Passo 3","Annulla","Altro cartello","Annulla","Chiudi guida"],
  7:["Clic D","Cerrar","Menú","Recolocar","Paso 3","Cancelar","Otra señal","Cancelar","Cerrar ayuda"],
  8:["Dir.","Fechar","Menu","Reposicionar","Etapa 3","Cancelar","Outra placa","Cancelar","Fechar ajuda"],
  9:["右押し","閉じる","メニュー","再配置","手順3","移動取消","再選択","取消","説明終了"],
  10:["우클릭","닫기","메뉴","다시 배치","3단계","이동 취소","다시 선택","취소","도움 닫기"],
  11:["PPM","Zamknij","Menu","Od nowa","Krok 3","Anuluj ruch","Inny znak","Anuluj","Zamknij opis"],
  12:["ПКМ","Закрыть","Меню","Заново","Шаг 3","Отмена","Сменить","Отмена","Скрыть"]
};
export function shortBack(language:number,back:string){
  const parts=labels[language]||labels[3],i=keys.indexOf(back==="menu"?"tostep1":back);
  return i<0?"":parts[0]+" · "+parts[i+1];
}
