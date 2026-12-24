import zhHant from "./zhHant";
import de from "./de";
import fr from "./fr";
import it from "./it";
import es from "./es";
import pt from "./pt";
import ja from "./ja";
import ko from "./ko";
import pl from "./pl";
import ru from "./ru";

// Indexed by the shared language number. 1 (zh-HANS) and 3 (en) are written in the source.
export default {2:zhHant,4:de,5:fr,6:it,7:es,8:pt,9:ja,10:ko,11:pl,12:ru} as Record<number,Record<string,string>>;
