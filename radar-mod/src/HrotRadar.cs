// HROT 雷达 Mod v1.0 —— 外部只读透明覆盖层
// 只用 ReadProcessMemory 读取 HROT.exe（32 位 Delphi，ImageBase 0x400000 固定）的全局数据：
//   玩家坐标 / 朝向 / 生命 / 护甲 + 关卡固定实体表（物品、武器、弹药、医疗、护甲、钥匙、开关）。
// 不注入 DLL、不写游戏内存、不改游戏文件。F8 开关覆盖层，F9 切换“仅最近目标”模式。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace HrotRadar
{
    internal static class Native
    {
        public const int PROCESS_VM_READ = 0x0010;
        public const int PROCESS_QUERY_INFORMATION = 0x0400;

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "ReadProcessMemory")]
        public static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr addr, byte[] buf, IntPtr size, out IntPtr read);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll")]
        public static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")]
        public static extern bool ClientToScreen(IntPtr h, ref POINT p);
        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr h, int idx);
        [DllImport("user32.dll")]
        public static extern int SetWindowLong(IntPtr h, int idx, int val);
        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X, Y; }
    }

    internal sealed class Thing
    {
        public int Id;
        public float X, Y, Z;
        public string Name;
        public int Cat;
    }

    internal sealed class RadarForm : Form
    {
        // ---- 模块相对地址（HROT.exe 模块基址 0x400000，无 ASLR）----
        const int R_PLAYER_POS = 0x13CA170;   // x, y, z (float)
        const int R_PLAYER_DIRX = 0x13CA188;  // -sin(yaw)
        const int R_PLAYER_DIRZ = 0x13CA190;  // -cos(yaw)
        const int R_PLAYER_HP = 0x13CA194;    // int32
        const int R_PLAYER_ARMOR = 0x13D7770; // int32
        const int R_THINGS = 0x14B7D90;       // 0x68 字节/条，[type][x][y][z]...
        const int THING_STRIDE = 0x68;
        const int THING_MAX = 512;

        // ---- 类别 ----
        const int CAT_WEAPON = 1, CAT_AMMO = 2, CAT_HEALTH = 3, CAT_ARMOR = 4, CAT_KEY = 5, CAT_SWITCH = 6, CAT_ITEM = 7;

        static readonly Color[] CatColors = new Color[]
        {
            Color.White,
            Color.FromArgb(255, 150, 40),    // 武器 橙
            Color.FromArgb(255, 230, 60),    // 弹药 黄
            Color.FromArgb(80, 255, 110),    // 医疗 绿
            Color.FromArgb(60, 140, 255),    // 护甲 蓝
            Color.FromArgb(0, 255, 240),     // 钥匙/钥匙柱 青
            Color.FromArgb(200, 200, 200),   // 开关 灰
            Color.FromArgb(255, 120, 255)    // 道具 紫
        };

        static readonly string[] CatNames = new string[]
        { "", "武器", "弹药", "医疗", "护甲", "钥匙", "开关", "道具" };

        static readonly HashSet<string> WeaponNames = new HashSet<string>(new string[]
        { "samopal", "tarasnice", "brokovnice", "pistole", "kulomet", "bleskomet", "vrcidlo", "srp", "brno", "projektor", "vypoustec" });

        static readonly HashSet<string> ItemNames = new HashSet<string>(new string[]
        { "medaile", "konzerva", "mapa", "rusted", "silver", "gold", "pivo", "pivobasa", "babuska1" });

        // ---- NameData：type id | 名称 ; ...（由 HROT.exe 的 call 0xdbe7e0 定义调用提取）----
        static readonly string NameData = "1|lampa;2|sky;3|elektro0;4|elektro1b;5|elektro2b;6|elektro3b;7|lampa_dmg;8|lampa2;9|lampazed;10|amplion;11|lustr_dmg;12|lustr;13|zarivka;14|zarivka_zhas;15|zarivka_dmg;16|svicka;17|svicen;18|dzban;19|dzban_dmg;20|dzban5;21|butan;22|tukabel2;24|potrubi;25|traverza;26|umyvadlo;27|zachod;28|strela;29|strela2;30|strela3;31|raketa;33|kejdovec_gib;34|pinky_gib0;35|hor_gib;36|pinky_gib1;39|vez;40|switch1_0;41|switch1_1;42|switch2_0;43|switch2_1;44|switch3_0;45|switch3_0b;46|switch3_1;47|kohout;48|switch4_0;49|switch4_0b;50|switch4_1;51|rusted;52|popelnicek;53|luna;54|nabytek;55|kd;56|lahudky;57|odevy;58|kos;59|kontejner;60|vaha;61|pokladna;62|mlynek;63|limca_zluta;64|limca_cervena;65|kolotoc;66|zemekoule;67|jazyk;68|disko;69|teslatv;70|odtah;71|hodinky;72|konzul;73|komin;74|komin2;75|sanitka;76|saniblik;77|psylo4;78|cibule;79|lebka;80|hodiny_dmg;81|hodiny;82|sud;83|trans;84|zavody;85|potrubi3;86|vodarna;87|potrubi4;88|stroj;89|stroj2;90|strojbox;91|trubki;93|salat;94|mon;95|tunel1;96|tunel2;97|plastika1;98|za_mir;99|holubice;100|zidle0;101|zidle1;102|zidle2;103|zidle3;104|stul;105|okno;106|koleje;107|metro;108|wc_chlapi;109|wc_pipky;110|wc_logo;111|wc_dmg;112|lenin;113|lenin_dmg;114|lenin_dmg2;115|cedule_kocar;116|cedule_nekourit;117|cedule_sipka;118|cedule_linky;119|cedule_linky_dmg;120|cedule_dmg;121|turniket;122|vzduchna;123|vzduchnavrt;124|ventilace;125|ventilace;126|nakladove;128|mriz;129|mriz;130|bakelit;131|bakelit_dmg;132|logo;133|gib0;134|gib1;135|gib2;136|gib3;137|noha;138|zombie_gib;139|smaskou_gib;140|maso;141|maso_dmg;142|patrona4;143|ovcak_gib;144|samopal;145|tarasnice;148|granat;149|cirkularka;150|pedro;151|mleko;152|mleko2;153|mina;154|minaoff;156|brokovnice;157|studnabok;158|dyne;159|hrob3;160|gule;161|hrob3_dmg;162|bsp;163|ammo_brok;164|ammo_sam;165|sudgib0;166|sudgib1;168|gibswitch1;169|gibplech;170|gibdrevo;171|s100;172|kosmonautu;173|gibuni;174|trubka;176|poklopruka;177|popelnice;178|zachod_dmg;179|zachod_dmg2;180|kotel;181|rozvadec;182|labute;183|podstavec;185|masna;187|potrubi33;188|balik;189|susak;190|rozvadec2;191|rozvadec3;192|telefon;193|sifon;194|obvaz;196|teslatv_dmg;197|strom;198|strecha;199|avie;200|rozvadec_dmg;201|vitrina;202|vitrina_dmg;203|hasicak;204|zombstrela;205|silver;206|gold;207|armor;208|karoserie;209|strep;210|most;211|bobina;212|vagon1;213|cibule_vys;214|lampa3;215|lampa3_dmg;216|kanal1;217|hrob1;218|tunel3;219|tuneltest;221|mrtvola1;222|mrtvola2;223|mrtvola3;224|jerab;225|stalinec;226|nakladac;227|betonpotrubi;228|kosmonauti;229|kyselina;230|patrona2;231|patrona3;232|konstrukce;233|cedule_ded;234|lampa4;235|lampa4_bulp;236|lampa4_bulp_dmg;237|hodiny2;238|cedule_metro;239|ammo_pis;240|ammo_pis2;241|ammo_rpg;242|metro2;243|ammo_sam2;244|ammo_rpg2;245|ammo_brok2;246|ammo_min;247|bleskomet;248|stozar;249|telefon2;250|gottwaldova;251|kanal2;252|kanal2_dmg;253|vn;254|strom2;255|zizka;256|znak;257|vzduchnavod;258|garaze;259|galanterka;260|bufet;261|moda;262|ovoce;263|tuzex;264|mlekop;265|potraviny;266|hrot;267|medkit;268|pistole;269|obvaz2;270|kulkule;271|kulkule2;272|babuska1;273|babuska2;274|babuska3;275|babuska4;276|babuska5;277|babuska6;278|babuska7;279|babuska8;280|babuska9;281|sectoroversector1;282|vypoustec;283|info_raketa;284|trubki2;285|trubka_dolu;286|trubka_dolu_bok;287|zaval2;288|pikoworld;289|zvyka;290|piko2;291|piko3;292|piko4;293|piko5;295|blikacka;297|luzko;298|luzko_dmg;299|kniha_lenin;300|kniha_lenin2;301|svickaoff;302|tunel4;303|repro;304|sloupek_rusted;305|sloupek_rusted_key;306|sloupek_silver;307|sloupek_silver_key;308|sloupek_gold;309|sloupek_gold_key;310|dvorak;311|tablo;312|stul2;313|basket;314|telovychova;315|reflektor;316|reflektor_dmg;317|tunel5;318|prkno;319|stul3;320|lampazed_dmg;321|5let;322|ksc1;323|ksc2;324|ksc3;325|dzban2;326|strecha_bubenec;327|tunel1_c;328|tunel1_cb;329|bub_kolo;330|bub_cibule;331|lustr2;332|lustr2_dmg;333|switch_paka_0;334|switch_paka_1;335|strecha_bubenec2;336|batoh;337|lampa4_one;338|bub_lapac;339|kanal3;340|kanal3_dmg;341|trubicka;342|sectoroversector2;343|retez;344|retez2;345|retez3;346|bub_remen;347|mapa;348|mapa_dmg;349|ammo_bat;350|prasklina1;351|welcome;352|motorka;353|motorka_dmg;354|kalva;355|radio;356|lebky;357|lebky2;358|medaile;359|hovno;360|tatramatka;361|tatrabuben;362|biomat;363|tatramatka2;364|prukopnik;365|trubka_klikihak;366|tukabel;367|skrin;368|skrin_dvere;369|skrin_sat;370|skrin_sat_dvere;371|skrin_roz;372|skrin_roz_dvere;373|skrin_roz_dvere2;374|regal;375|lid_dira;376|husitska;377|zavora;378|zavora_o;379|vydech;380|okno2;381|miska;382|stozar2;383|hrob2;384|hrob2_dmg;385|mrtvola_gott;386|most2;387|podpera;388|balon;389|sectoroversector3;390|cabely1;391|prasklina2;392|rozvadec2_dmg;393|rozvadec3_dmg;394|skrin_roz_dmg;395|konska;396|vana;397|jumppad;398|ventilacemriz;399|fontana;400|lampapit;401|banka;402|paveza;403|gibuni;404|okno3;405|masky;406|projev;407|projektor;408|projektork;409|opona;410|sectoroversector4;411|kulatystul;412|kulatalampa;413|kulatalampa_dmg;414|zidlekino;415|pinkybal;416|ohnostroj;417|lampazed2;418|lampazed2_dmg;419|konzerva;420|silo;421|vlajky;422|manes;423|bedna;424|pivo;425|kulatalampa2;426|kulatalampa2_dmg;427|pravo;428|kladno;429|fronta;430|kupredu;431|umysly;432|az5;433|podpera2;434|gustav;435|gustav_dmg;436|bakelit_dmg;437|rulicka;438|cihla;439|cihla2;440|brno;441|strecha_toc1;443|strecha_toc3;444|pamlsek;445|louc;446|sud2;447|strom3;448|klenba;449|tunel1_b;450|trun;451|medved_gib;452|parohy;453|strela4;454|sloup;455|digihra;456|strecha_houska;457|kun_gib;458|dzber;459|sip;460|granat2;461|az5;462|radio2;463|radio3;464|sectoroversector2b;465|sekera;466|traverza2;467|bp;468|bp2;469|bpcedule;470|lustr3;471|skrin_dmg;472|plakaty;473|knedlicek;474|ammo_hus;475|ammo_hus2;476|bp_dmg;477|parohy_dmg;478|panel;479|dulnivez;480|dulnivez2;481|prasklina3;482|dulniklec;483|lanovka;484|drezina;485|drezina_pult1;486|drezina_pult2;487|cylindr;488|navest0;489|navest1;490|navest2;491|zaval;492|piano;493|pianokey;494|klavesy;495|klavesy_tlac;496|varhany;497|varhany2;498|konzul_0;499|konzul_1;500|konzul_2;501|konzul_3;502|konzul_4;503|drezina_pult3;504|drezina_pult4;505|drezina_pult5;506|balvan;507|switch5_0;508|kombajn;509|kombajn2;510|psylo;511|hrib;512|kombajncol;513|lanovka_dmg;514|v_podvozek;515|sprcha;516|kohoutek;517|zebrik_new_top;518|zebrik_new;519|v_tunel;520|v_light;521|v_light_dmg;522|cedule40;523|konstrukce;524|rohlik;525|sloup2;526|vozik;527|lavice;528|strecha_kos;529|hrbitov;530|tunel3_b;531|ghost;532|sutr;533|tunel1_z;534|pomnik1;535|tunel_sup;536|louc_off;537|svickaoff;538|vitrina2;539|cihla3;540|cihla4;541|lopata;542|trubka_col1;543|trubka_colz;544|strecha_sat;545|vnsloup;546|vnsloup2;547|vnstrecha;548|hydrant;549|hydrant_dmg;550|rychlostrelba;551|h2so4;552|bedna2;553|jerabkolej;554|jerab2;555|rozvadec4;556|zebrik_1;557|trubka_colz2;558|kolo;559|trubka_col2;560|ltbase;561|darek;562|gastrobody;563|pohled;564|soucastky;565|vetrak;566|vetrak_dmg;567|majovedny;568|strecha_kas2;569|strecha_kas1;570|strecha_kas3;571|karlos;572|tunel1_k;573|tunel2_k;574|sud3;575|sud2b;576|busek;577|had_gib0;578|had_gib1;579|busek2;580|horsekey;581|sloupek_horse;582|sloupek_horse_key;583|kosmonaut;584|kapic_gib;585|strecha_bel1;586|strecha_bel2;587|strecha_bel3;588|mlyn;589|kriz;590|mlyndesk;591|mlynvod;592|kadibudka;593|kukacky;594|kukackykyv;595|kukackadvere;596|kukacka;597|rucicka;598|medaile2;599|medaile3;600|tunel5_b;601|strecha_zam;602|kukacky_dmg;603|degustace;604|kniha_bab;605|kniha_bab2;606|ohniste;607|ul;608|striska;609|svodidla;610|svodidla_z;611|svodidla_5;612|svodidla_x;613|s100;614|sanitka;615|avie;616|cedule_prednost;617|cedule_rati;618|cedule_rati2;619|mandl;620|mandl2;621|babicka;622|obchod;623|traverza2;624|mlyn_col;625|kastrulek;626|bubny;627|houfnice;628|kvetak;629|vysavac_uklid;630|vysavac;631|dobrosov1;632|dobrosov2;634|zabradli1;635|zabradli2;636|zabradli3;637|zabradli4;638|zabradli5;639|zabijak;640|kulomet;641|kulomet_0;642|tunel1_d;643|rochling;644|zataras;645|tunel1_d5;646|tunel5_d;647|tunel1_m;648|bakelit_off;649|windtunnel;650|windtunnel_roh;651|sectoroversector2_dmg;652|babicka;653|talir;654|strecha_zam2;655|cedule_zakaz;656|basa;657|talire;658|switch5_1;659|teslatv2;660|jarmila;661|autodrom;662|auticko;663|auticko2;664|mlok_gib;665|orlojbox2;666|zebrik_1_notop;667|mlok_gib2;668|vytah;669|vytah_zavazi;670|traverza3;671|okno4;672|zvonek;673|zvonek2;674|zvonek3;675|zabradli6;676|hydrant2;677|hydrant2_dmg;678|vytah_lano;679|vytah_kolo;680|vytah_kolola;681|skrin2;682|skrin3;683|skrin3_dmg;684|skrin2_dmg;685|lampice;686|lampice_dmg;687|budka;688|schranky;689|rohozka;690|postovni;691|dopis;692|postovni_dmg;693|nas_uran;694|krtek;695|topirna;696|pradlo;697|slipy;699|obchod_strecha;700|obchodregal;701|pivobasa;702|kontejner;703|pneu;704|pneu2;705|motor;706|kal5;707|kal1;708|kal2;709|kal3;710|kal4;711|kal6;712|kal7;713|kal8;714|kal9;715|kal10;716|kal11;717|kal12;718|kalendar;719|jzp_t1;720|jzp_esk;721|pet;722|jzp;723|jzp_butt;724|jzp_kos1;725|jzp_kos2;726|rucicka2;727|zvon;728|jzp_vydech;729|orlojbox;730|tunel1_j;731|tunel3_j;732|pomlazka;732|srp;733|vrcidlo;734|skala;735|obraz;736|horsekey;737|klec;738|vzkaz;739|rathaus;740|orloj;741|orloj_kal;742|orloj_hve;743|orloj_kru;744|orloj_r1;745|orloj_mes;746|orloj_r2;747|orloj_sun;748|orlojstroj;749|apostol1;750|apostol2;751|koleso2;752|koleso;753|rat_strech1;754|tunel1_so;755|tunel2_so;756|tunel1_so2;757|mrtvola_noha;758|rat_strech2;759|rat_strech3;760|rat_tunel;761|orloj_int;762|orloj_dve;763|orloj_ruk;764|trdlo;765|orloj_dmg;766|strecha2;767|vzkaz_orloj;768|naberac;769|naberac2;770|pec;771|sectoroversector4b;772|skvara;773|skvarao;774|grill;775|pecinka;776|clip;777|hadr;778|zaval2pos;779|nehlucte1;780|nehlucte2;781|videostp;782|vid1;783|vid2;784|vid3;785|vid4;786|vid5;787|vid6;788|kamera;789|nastenka;790|suplik;791|silver_zem;792|zavazek;793|nastenka2;794|nastenka3;795|sanon;796|bony;797|skakadlo;798|plavecky;799|strech_bazen;800|kruh;801|lavice2;802|nemskrin;803|nemcok;804|okno5;805|dulniklec2;806|injekce;807|vozik2;808|kriz2;809|kniha_mlok;810|kniha_mlok2;811|nem_vez;812|prepravka;813|nemocnice;814|nastenka4;815|umyvadlo_dmg;816|rtg;817|rtg0;818|rtg_stroj;819|dulniklec3;820|navleky;821|atomovka;822|tunel2_w;823|tunel1_w;824|sliz;825|lasergate;826|vlajka_mlok;827|stihacka;828|kaca;829|kaca2;830|kaca3;831|mrtvola4;832|sliz2;833|ryba;834|ryby;835|zlato;836|vlajka_sov;837|vlajka_cs;838|vlajka_nic;839|lampastra;840|cube;841|anus;842|zabradli3x3;843|vb;844|strasloup;845|strasloup2;846|za_soc;847|strech_bubny;848|motorak;849|strech_voda;850|vagon2;851|vitrina3;852|lampa5;853|lampa5_bulp;854|bufet2;855|bufet2_dmg;856|ds";

        // ---- ZhData：type id | 中文显示名 ; ...（雷达标签显示用；分类仍按 NameData 的原始名做）----
        static readonly string ZhData = "1|灯;2|天空;3|电气装置0;4|电气装置1b;5|电气装置2b;6|电气装置3b;7|灯（破损）;8|灯2;9|壁灯;10|扩音喇叭;11|吊灯（破损）;12|吊灯;13|日光灯;14|日光灯（熄灭）;15|日光灯（破损）;16|蜡烛;17|烛台;18|水罐;19|水罐（破损）;20|水罐5;21|丁烷气罐;22|粗电缆2;24|管道;25|钢梁;26|洗手池;27|马桶;28|箭矢;29|箭矢2;30|箭矢3;31|火箭;33|粪兵残肢;34|小恶魔残肢0;35|矿工残肢;36|小恶魔残肢1;39|塔;40|开关1（0）;41|开关1（1）;42|开关2（0）;43|开关2（1）;44|开关3（0）;45|开关3（0b）;46|开关3（1）;47|水龙头;48|开关4（0）;49|开关4（0b）;50|开关4（1）;51|锈蚀钥匙;52|垃圾桶;53|月亮;54|家具;56|熟食;57|服装;58|垃圾筐;59|垃圾箱;60|台秤;61|收银台;62|小磨坊;63|黄色柠檬汽水;64|红色柠檬汽水;65|旋转木马;66|地球仪;67|舌头;68|迪斯科;69|特斯拉电视;70|拖车;71|手表;72|控制台;73|烟囱;74|烟囱2;75|救护车;76|白色救护车;77|毒蘑菇4;78|洋葱;79|头骨;80|钟（破损）;81|钟;82|桶;83|变压器;84|工厂;85|管道3;86|水厂;87|管道4;88|机器;89|机器2;90|机器箱;91|小管子;93|生菜;94|显示器;95|隧道1;96|隧道2;97|浮雕1;98|和平标语;99|鸽子;100|椅子0;101|椅子1;102|椅子2;103|椅子3;104|桌子;105|窗户;106|铁轨;107|地铁;108|男厕;109|小便池;110|厕所标志;111|厕所（破损）;112|列宁像;113|列宁像（破损）;114|列宁像（破损2）;115|婴儿车标志牌;116|禁止吸烟牌;117|箭头指示牌;118|线路指示牌;119|线路指示牌（破损）;120|标志牌（破损）;121|闸机;122|通风管;123|通风钻孔;124|通风口;125|通风口;126|货运;128|格栅;129|格栅;130|电木箱;131|电木箱（破损）;132|标志;133|碎肉0;134|碎肉1;135|碎肉2;136|碎肉3;137|腿;138|僵尸残肢;139|防毒面具兵残肢;140|肉块;141|肉块（破损）;142|弹壳4;143|牧羊犬残肢;144|冲锋枪;145|胡斯手炮;148|手雷;149|圆锯;150|佩德罗;151|牛奶;152|牛奶2;153|地雷;154|地雷（关闭）;156|霰弹枪;157|井壁;158|南瓜;159|坟墓3;160|圆球;161|坟墓3（破损）;163|霰弹;164|冲锋枪弹;165|桶碎片0;166|桶碎片1;168|开关碎片1;169|铁皮碎片;170|木屑碎片;171|S100;172|宇航员;173|碎块;174|管子;176|井盖;177|垃圾箱;178|马桶（破损）;179|马桶（破损2）;180|锅炉;181|配电箱;182|天鹅;183|底座;185|肉铺;187|管道33;188|包裹;189|晾架;190|配电箱2;191|配电箱3;192|电话;193|存水弯;194|绷带;196|特斯拉电视（破损）;197|树;198|屋顶;199|阿维亚货车;200|配电箱（破损）;201|展示柜;202|展示柜（破损）;203|灭火器;204|僵尸飞弹;205|银钥匙;206|金钥匙;207|护甲;208|车身;209|碎片;210|桥;211|线圈;212|车厢1;213|洋葱（高）;214|灯3;215|灯3（破损）;216|下水道1;217|坟墓1;218|隧道3;219|测试隧道;221|尸体1;222|尸体2;223|尸体3;224|起重机;225|斯大林像;226|装载机;227|混凝土管;228|宇航员们;229|酸液;230|弹壳2;231|弹壳3;232|结构件;233|村庄指示牌;234|灯4;235|灯4（灯泡）;236|灯4（灯泡破损）;237|钟2;238|地铁指示牌;239|手枪弹;240|手枪弹（大盒）;241|火箭弹;242|地铁2;243|冲锋枪弹（大盒）;244|火箭弹（大盒）;245|霰弹（大盒）;246|地雷;247|闪电枪;248|旗杆;249|电话2;250|哥特瓦尔德;251|下水道2;252|下水道2（破损）;253|高压电;254|树2;255|扬·日什卡;256|徽章;257|通风导管;258|车库;259|小百货店;260|小吃部;261|时装店;262|水果;263|外汇商店;264|牛奶机;265|食品店;266|尖刺;267|急救包;268|手枪;269|绷带（大）;270|子弹;271|子弹2;272|套娃;273|套娃2;274|套娃3;275|套娃4;276|套娃5;277|套娃6;278|套娃7;279|套娃8;280|套娃9;281|横幅1;282|发射器;283|信号弹;284|小管子2;285|下弯管;286|下弯侧管;287|瓦砾堆2;288|皮科世界;289|口香糖;290|皮科2;291|皮科3;292|皮科4;293|皮科5;295|闪烁灯;297|床;298|床（破损）;299|列宁著作;300|列宁著作2;301|蜡烛（熄灭）;302|隧道4;303|扬声器;304|锈钥匙柱;305|锈钥匙柱（钥匙）;306|银钥匙柱;307|银钥匙柱（钥匙）;308|金钥匙柱;309|金钥匙柱（钥匙）;310|德沃夏克;311|展板;312|桌子2;313|篮球架;314|体育;315|探照灯;316|探照灯（破损）;317|隧道5;318|木板;319|桌子3;320|壁灯（破损）;321|五年计划;322|捷共标志1;323|捷共标志2;324|捷共标志3;325|水罐2;326|布贝内茨屋顶;327|隧道1c;328|隧道1cb;329|布贝内茨车轮;330|布贝内茨洋葱;331|吊灯2;332|吊灯2（破损）;333|拉杆开关（0）;334|拉杆开关（1）;335|布贝内茨屋顶2;336|背包;337|灯4（单只）;338|布贝内茨捕集器;339|下水道3;340|下水道3（破损）;341|细管;342|横幅2;343|锁链;344|锁链2;345|锁链3;346|布贝内茨皮带;347|地图;348|地图（破损）;349|电池;350|裂缝1;351|欢迎标语;352|摩托车;353|摩托车（破损）;354|颅骨;355|收音机;356|头骨堆;357|头骨堆2;358|奖章;359|粪便;360|塔特拉洗衣机;361|塔特拉滚筒;362|生物垫;363|塔特拉洗衣机2;364|先驱者雕像;365|曲柄管;366|粗电缆;367|储物柜;368|储物柜门;369|衣柜;370|衣柜门;371|配电柜;372|配电柜门;373|配电柜门2;374|货架;375|顶盖孔;376|胡斯派标志;377|闸门;378|闸门（开）;379|排气口;380|窗户2;381|碗;382|旗杆2;383|坟墓2;384|坟墓2（破损）;385|哥特瓦尔德尸体;386|桥2;387|支柱;388|气球;389|横幅3;390|电缆1;391|裂缝2;392|配电箱2（破损）;393|配电箱3（破损）;394|配电柜（破损）;395|马形雕像;396|浴缸;397|弹跳板;398|通风格栅;399|喷泉;400|饮水处灯;401|银行;402|盾牌;403|碎块;404|窗户3;405|面具;406|演讲标语;407|投射器;408|投影仪;409|幕布;410|横幅4;411|圆桌;412|圆灯;413|圆灯（破损）;414|影院座椅;415|小恶魔头;416|烟花;417|壁灯2;418|壁灯2（破损）;419|罐头;420|筒仓;421|旗帜;422|马内斯;423|箱子;424|啤酒;425|圆灯2;426|圆灯2（破损）;427|法律标语;428|克拉德诺;429|队列;430|前进标语;431|标语;432|AZ-5 出口按钮;433|支柱2;434|古斯塔夫;435|古斯塔夫（破损）;436|电木箱（破损）;437|滚轴;438|砖块;439|砖块2;440|布尔诺霰弹枪;441|托奇尼克屋顶1;443|托奇尼克屋顶3;444|零食;445|火把;446|桶2;447|树3;448|拱顶;449|隧道1b;450|王座;451|熊残肢;452|鹿角;453|箭矢4;454|柱子;455|电子游戏机;456|霍斯卡城堡屋顶;457|貂残肢;458|水槽;459|箭;460|手雷2;461|AZ-5 出口按钮;462|收音机2;463|收音机3;464|横幅2b;465|斧头;466|钢梁2;467|安全海报;468|安全海报2;469|安全标语牌;470|吊灯3;471|储物柜（破损）;472|海报;473|小面团子;474|胡斯弩箭;475|胡斯弩箭（大盒）;476|安全海报（破损）;477|鹿角（破损）;478|控制面板;479|矿井井架;480|矿井井架2;481|裂缝3;482|矿井罐笼;483|缆车;484|轨道车;485|轨道车台1;486|轨道车台2;487|圆筒;488|指示牌0;489|指示牌1;490|指示牌2;491|瓦砾堆;492|钢琴;493|琴键;494|琴键组;495|键盘按钮;496|管风琴;497|管风琴2;498|控制台0;499|控制台1;500|控制台2;501|控制台3;502|控制台4;503|轨道车台3;504|轨道车台4;505|轨道车台5;506|巨石;507|开关5（0）;508|联合收割机;509|联合收割机2;510|毒蘑菇;511|牛肝菌;512|收割机部件;513|缆车（破损）;514|车辆底盘;515|淋浴;516|小水龙头;517|新梯子（顶）;518|新梯子;519|车辆隧道;520|车灯;521|车灯（破损）;522|40号标牌;523|结构件;524|小面包;525|柱子2;526|小车;527|长椅;528|科斯屋顶;529|墓地;530|隧道3b;531|幽灵;532|碎石;533|隧道1z;534|纪念碑1;535|隧道（上）;536|火把（熄灭）;537|蜡烛（熄灭）;538|展示柜2;539|砖块3;540|砖块4;541|铁锹;542|管柱1;543|管柱z;544|萨特屋顶;545|高压电柱;546|高压电柱2;547|高压电屋顶;548|消防栓;549|消防栓（破损）;550|速射比赛;551|硫酸;552|箱子2;553|起重轨道;554|起重机2;555|配电箱4;556|梯子1;557|管柱z2;558|轮子;559|管柱2;560|轻坦基座;561|礼物;562|餐盘;563|明信片;564|零件;565|风扇;566|风扇（破损）;567|五一标语;568|卡斯珀克屋顶2;569|卡斯珀克屋顶1;570|卡斯珀克屋顶3;571|卡洛斯;572|隧道1k;573|隧道2k;574|桶3;575|桶2b;576|布舍克红酒;577|蛇残肢0;578|蛇残肢1;579|布舍克红酒2;580|马钥匙;581|马钥匙柱;582|马钥匙柱（钥匙）;583|宇航员;584|残肢;585|贝尔屋顶1;586|贝尔屋顶2;587|贝尔屋顶3;588|磨坊;589|十字架;590|磨坊台;591|磨坊水槽;592|茅房;593|布谷鸟钟;594|布谷鸟钟摆;595|布谷鸟钟门;596|布谷鸟;597|指针;598|奖章2;599|奖章3;600|隧道5b;601|城堡屋顶;602|布谷鸟钟（破损）;603|品鉴会;604|奶奶的书;605|奶奶的书2;606|篝火;607|蜂巢;608|屋檐;609|护栏;610|护栏z;611|护栏5;612|护栏x;613|S100;614|救护车;615|阿维亚货车;616|优先通行牌;617|拉季指示牌;618|拉季指示牌2;619|轧布机;620|轧布机2;621|老奶奶;622|商店;623|钢梁2;624|磨坊柱;625|小锅;626|鼓;627|榴弹炮;628|花椰菜;629|清洁吸尘器;630|吸尘器;631|多布罗绍夫1;632|多布罗绍夫2;634|栏杆1;635|栏杆2;636|栏杆3;637|栏杆4;638|栏杆5;639|杀手;640|机枪;641|机枪（基座）;642|隧道1d;643|罗希林;644|路障;645|隧道1d5;646|隧道5d;647|隧道1m;648|电木箱（关）;649|风洞;650|风洞弯角;651|横幅2（破损）;652|老奶奶;653|盘子;654|城堡屋顶2;655|禁止牌;656|包裹;657|盘子堆;658|开关5（1）;659|特斯拉电视2;660|雅米拉;661|碰碰车场;662|小汽车;663|小汽车2;664|蝾螈残肢;665|天文钟箱2;666|梯子1（无顶）;667|蝾螈残肢2;668|电梯;669|电梯配重;670|钢梁3;671|窗户4;672|铃铛;673|铃铛2;674|铃铛3;675|栏杆6;676|消防栓2;677|消防栓2（破损）;678|电梯缆绳;679|电梯轮;680|电梯轮盘;681|储物柜2;682|储物柜3;683|储物柜3（破损）;684|储物柜2（破损）;685|小灯;686|小灯（破损）;687|岗亭;688|信箱;689|门垫;690|邮政局;691|信件;692|邮政局（破损）;693|铀矿标语;694|鼹鼠;695|焚烧炉;696|衣物;697|内裤;699|商店屋顶;700|商店货架;701|啤酒箱;702|垃圾箱;703|轮胎;704|轮胎2;705|发动机;706|污泥5;707|污泥1;708|污泥2;709|污泥3;710|污泥4;711|污泥6;712|污泥7;713|污泥8;714|污泥9;715|污泥10;716|污泥11;717|污泥12;718|日历;721|PET瓶;726|指针2;727|钟;729|天文钟箱;730|隧道1j;731|隧道3j;732|镰刀;733|嗡鸣枪;734|岩石;735|画;736|马钥匙;737|笼子;738|留言;739|市政厅;740|天文钟;741|天文钟·日历;742|天文钟·星;743|天文钟·圆盘;744|天文钟·环1;745|天文钟·月;746|天文钟·环2;747|天文钟·日;748|天文钟机芯;749|使徒1;750|使徒2;751|车轮2;752|车轮;753|市政厅屋顶1;754|隧道1so;755|隧道2so;756|隧道1so2;757|尸体腿;758|市政厅屋顶2;759|市政厅屋顶3;760|市政厅隧道;761|天文钟内部;762|天文钟门;763|天文钟指针;764|捣杆;765|天文钟（破损）;766|屋顶2;767|天文钟留言;768|取料器;769|取料器2;770|炉子;771|横幅4b;772|熔渣;773|熔渣（开）;774|烤架;775|烤肉;776|夹子;777|抹布;778|瓦砾堆2（位置）;779|请勿喧哗1;780|请勿喧哗2;781|录像机关;782|影像1;783|影像2;784|影像3;785|影像4;786|影像5;787|影像6;788|摄像机;789|布告栏;790|抽屉;791|银钥匙（地面）;792|重物;793|布告栏2;794|布告栏3;795|雪橇车;796|骨头;797|跳板;798|泳池;799|泳池屋顶;800|圆圈;801|长椅2;802|医药柜;803|德国兵;804|窗户5;805|矿井罐笼2;806|注射器;807|小车2;808|十字架2;809|蝾螈之书;810|蝾螈之书2;811|德军塔楼;812|运输箱;813|医院;814|布告栏4;815|洗手池（破损）;816|X光机;817|X光机0;818|X光设备;819|矿井罐笼3;820|鞋套;821|原子弹;822|隧道2w;823|隧道1w;824|粘液;825|激光门;826|蝾螈旗;827|战斗机;828|鸭子;829|鸭子2;830|鸭子3;831|尸体4;832|粘液2;833|鱼;834|鱼群;835|黄金;836|苏联国旗;837|捷克斯洛伐克国旗;838|空旗;839|街灯;840|方块;841|肛门;842|栏杆3x3;844|稻草人柱;845|稻草人柱2;846|社会主义标语;847|布贝内茨屋顶（鼓）;848|轨道机动车;849|屋顶水塔;850|车厢2;851|展示柜3;852|灯5;853|灯5（灯泡）;854|小吃部2;855|小吃部2（破损）";

        Dictionary<int, string> names = new Dictionary<int, string>();
        Dictionary<int, string> zhNames = new Dictionary<int, string>();

        // ---- 配置 ----
        float cfgRange = 30f;
        float cfgFov = 90f;
        int cfgMaxMarkers = 14;
        int cfgKeyToggle = 0x77;   // F8
        int cfgKeyMode = 0x78;     // F9
        bool cfgShowDistance = true;
        string cfgLog = "";

        // ---- 运行时 ----
        IntPtr gameHwnd = IntPtr.Zero;
        IntPtr hProc = IntPtr.Zero;
        uint pid = 0;
        long moduleBase = 0x400000;
        System.Windows.Forms.Timer timer = new Timer();
        bool overlayOn = true;
        bool nearestOnly = false;
        bool keyToggleWasDown = false, keyModeWasDown = false;
        bool dataOk = false;

        float px, py, pz, fx = 0, fz = 1;
        int hp = -1, armor = -1;
        List<Thing> things = new List<Thing>();
        int thingsReadCount = 0;
        DateTime lastThingsRead = DateTime.MinValue;
        string statusText = "";

        public RadarForm()
        {
            try
            {
                string dir = AppDomain.CurrentDomain.BaseDirectory;
                string ini = Path.Combine(dir, "HrotRadar.ini");
                if (File.Exists(ini)) LoadIni(ini);
            }
            catch { }

            foreach (string kv in NameData.Split(';'))
            {
                if (kv.Length == 0) continue;
                int bar = kv.IndexOf('|');
                if (bar <= 0) continue;
                int id = int.Parse(kv.Substring(0, bar), CultureInfo.InvariantCulture);
                names[id] = kv.Substring(bar + 1);
            }

            foreach (string kv in ZhData.Split(';'))
            {
                if (kv.Length == 0) continue;
                int bar = kv.IndexOf('|');
                if (bar <= 0) continue;
                int zid = int.Parse(kv.Substring(0, bar), CultureInfo.InvariantCulture);
                zhNames[zid] = kv.Substring(bar + 1);
            }

            FormBorderStyle = FormBorderStyle.None;
            TopMost = true;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black;
            TransparencyKey = Color.Black;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            Text = "HROT Radar";

            timer.Interval = 33;
            timer.Tick += OnTick;
            timer.Start();
        }

        void LoadIni(string ini)
        {
            foreach (string line in File.ReadAllLines(ini, Encoding.UTF8))
            {
                string s = line.Trim();
                if (s.Length == 0 || s.StartsWith(";") || s.StartsWith("[") || s.StartsWith("#")) continue;
                int eq = s.IndexOf('=');
                if (eq <= 0) continue;
                string k = s.Substring(0, eq).Trim();
                string v = s.Substring(eq + 1).Trim();
                if (k == "Range") cfgRange = float.Parse(v, CultureInfo.InvariantCulture);
                else if (k == "Fov") cfgFov = float.Parse(v, CultureInfo.InvariantCulture);
                else if (k == "MaxMarkers") cfgMaxMarkers = int.Parse(v, CultureInfo.InvariantCulture);
                else if (k == "ToggleKey") cfgKeyToggle = ParseKey(v);
                else if (k == "ModeKey") cfgKeyMode = ParseKey(v);
                else if (k == "ShowDistance") cfgShowDistance = (v == "1" || v.ToLower() == "true");
                else if (k == "Log") cfgLog = v;
            }
            if (cfgFov < 30) cfgFov = 30;
            if (cfgFov > 140) cfgFov = 140;
            if (cfgRange < 5) cfgRange = 5;
            if (cfgMaxMarkers < 1) cfgMaxMarkers = 1;
        }

        static int ParseKey(string v)
        {
            v = v.Trim().ToUpperInvariant();
            if (v.StartsWith("0X")) return int.Parse(v.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            if (v.Length > 1 && v[0] == 'F')
            {
                int n;
                if (int.TryParse(v.Substring(1), out n) && n >= 1 && n <= 12) return 0x6F + n; // F1=0x70
            }
            return 0x77;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x20; // WS_EX_LAYERED | WS_EX_TRANSPARENT（点击穿透）
                return cp;
            }
        }

        void Log(string s)
        {
            if (string.IsNullOrEmpty(cfgLog)) return;
            try { File.AppendAllText(cfgLog, DateTime.Now.ToString("HH:mm:ss ") + s + "\r\n"); } catch { }
        }

        // ---------- 进程 / 内存 ----------
        bool EnsureGame()
        {
            if (gameHwnd != IntPtr.Zero && Native.IsWindow(gameHwnd)) { }
            else
            {
                gameHwnd = Native.FindWindow("TForm1", null);
                if (gameHwnd == IntPtr.Zero) gameHwnd = Native.FindWindow("TForm1", "HROT");
            }
            if (gameHwnd == IntPtr.Zero) { dataOk = false; statusText = "等待 HROT 窗口 (TForm1)"; return false; }

            uint p = 0;
            Native.GetWindowThreadProcessId(gameHwnd, out p);
            if (p != pid)
            {
                if (hProc != IntPtr.Zero) Native.CloseHandle(hProc);
                hProc = IntPtr.Zero; pid = 0; moduleBase = 0;
                if (p != 0)
                {
                    IntPtr h = Native.OpenProcess(Native.PROCESS_VM_READ | Native.PROCESS_QUERY_INFORMATION, false, (int)p);
                    if (h != IntPtr.Zero)
                    {
                        try
                        {
                            using (Process pr = Process.GetProcessById((int)p))
                                moduleBase = pr.MainModule.BaseAddress.ToInt64();
                        }
                        catch { moduleBase = 0x400000; }
                        if (moduleBase == 0) moduleBase = 0x400000;
                        hProc = h; pid = p;
                    }
                }
            }
            return hProc != IntPtr.Zero;
        }

        bool ReadMem(long addr, byte[] buf)
        {
            IntPtr got;
            return Native.ReadProcessMemory(hProc, new IntPtr(addr), buf, new IntPtr(buf.Length), out got) && got.ToInt32() >= buf.Length;
        }

        bool ReadPlayer()
        {
            byte[] b = new byte[12];
            if (!ReadMem(moduleBase + R_PLAYER_POS, b)) return false;
            px = BitConverter.ToSingle(b, 0); py = BitConverter.ToSingle(b, 4); pz = BitConverter.ToSingle(b, 8);

            b = new byte[16];
            if (!ReadMem(moduleBase + R_PLAYER_DIRX, b)) return false; // 0x13CA188: dirx, 0, dirz?, ...
            float dx = BitConverter.ToSingle(b, 0);
            byte[] b2 = new byte[4];
            if (!ReadMem(moduleBase + R_PLAYER_DIRZ, b2)) return false;
            float dz = BitConverter.ToSingle(b2, 0);
            fx = -dx; fz = -dz;
            float len = (float)Math.Sqrt(fx * fx + fz * fz);
            if (len < 0.2f) return false;
            fx /= len; fz /= len;

            byte[] hb = new byte[4];
            if (ReadMem(moduleBase + R_PLAYER_HP, hb)) hp = BitConverter.ToInt32(hb, 0);
            if (ReadMem(moduleBase + R_PLAYER_ARMOR, hb)) armor = BitConverter.ToInt32(hb, 0);

            // sanity：玩家坐标不是 NaN 且在关卡范围内
            if (float.IsNaN(px) || float.IsNaN(pz) || px < -5000 || px > 5000 || pz < -5000 || pz > 5000) return false;
            if (hp <= 0 || hp > 1000) return false;
            return true;
        }

        void ReadThings()
        {
            List<Thing> list = new List<Thing>();
            byte[] rec = new byte[16];
            for (int i = 0; i < THING_MAX; i++)
            {
                if (!ReadMem(moduleBase + R_THINGS + (long)i * THING_STRIDE, rec)) break;
                int id = BitConverter.ToInt32(rec, 0);
                if (id == 0) break;
                float x = BitConverter.ToSingle(rec, 4), y = BitConverter.ToSingle(rec, 8), z = BitConverter.ToSingle(rec, 12);
                string nm;
                names.TryGetValue(id, out nm);
                if (nm == null) nm = "id" + id;
                int cat = CategoryOf(nm);
                if (cat == 0) continue;
                string zh;
                if (!zhNames.TryGetValue(id, out zh)) zh = nm;
                Thing t = new Thing();
                t.Id = id; t.X = x; t.Y = y; t.Z = z; t.Name = zh; t.Cat = cat;
                list.Add(t);
            }
            things = list;
            thingsReadCount = list.Count;
            lastThingsRead = DateTime.Now;
        }

        static int CategoryOf(string n)
        {
            if (n.StartsWith("ammo_")) return CAT_AMMO;
            if (n == "medkit" || n.StartsWith("obvaz")) return CAT_HEALTH;
            if (n == "armor") return CAT_ARMOR;
            if (n.IndexOf("key") >= 0 || n.StartsWith("sloupek_")) return CAT_KEY;
            if (WeaponNames.Contains(n)) return CAT_WEAPON;
            if (n.StartsWith("switch") || n == "kohout" || n == "az5" || n == "panel") return CAT_SWITCH;
            if (ItemNames.Contains(n)) return CAT_ITEM;
            return 0;
        }

        // ---------- 主循环 ----------
        void OnTick(object sender, EventArgs e)
        {
            PollKeys();

            if (!EnsureGame()) { if (overlayOn && Visible) { Visible = false; } return; }

            // 跟随游戏客户区
            Native.RECT rc;
            Native.GetClientRect(gameHwnd, out rc);
            Native.POINT origin = new Native.POINT();
            Native.ClientToScreen(gameHwnd, ref origin);
            int w = rc.R - rc.L, h = rc.B - rc.T;
            if (w > 0 && h > 0 && (Bounds.Width != w || Bounds.Height != h || Left != origin.X || Top != origin.Y))
                Bounds = new Rectangle(origin.X, origin.Y, w, h);

            bool vis = Native.IsWindowVisible(gameHwnd) && !Native.IsIconic(gameHwnd);
            if (vis != Visible) Visible = vis;

            dataOk = ReadPlayer();
            if (dataOk && (DateTime.Now - lastThingsRead).TotalSeconds > 1.0) ReadThings();

            // 关闭状态下也要重绘一次（OnPaint 会清成透明键色把旧画面擦掉）
            if (Visible) Invalidate();
        }

        void PollKeys()
        {
            bool down = (Native.GetAsyncKeyState(cfgKeyToggle) & 0x8000) != 0;
            if (down && !keyToggleWasDown) { overlayOn = !overlayOn; if (!overlayOn) Visible = true; }
            keyToggleWasDown = down;
            bool down2 = (Native.GetAsyncKeyState(cfgKeyMode) & 0x8000) != 0;
            if (down2 && !keyModeWasDown) nearestOnly = !nearestOnly;
            keyModeWasDown = down2;
        }

        // ---------- 绘制 ----------
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Color.Black);
            if (!overlayOn) return;
            int W = ClientSize.Width, H = ClientSize.Height;
            if (W <= 0 || H <= 0) return;

            using (Font fUi = new Font("Microsoft YaHei", 11f, FontStyle.Bold))
            using (Font fSm = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold))
            using (SolidBrush bText = new SolidBrush(Color.FromArgb(235, 235, 235)))
            {
                if (!dataOk)
                {
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.DrawString("HROT Radar：等待游戏进入关卡…（" + statusText + "）", fUi, bText, 24, 24);
                    return;
                }

                DrawMarkers(g, W, H, fSm);

                // 顶部信息条
                string head = string.Format(CultureInfo.InvariantCulture, "HROT 雷达  HP {0}  护甲 {1}  X {2:0.0}  Z {3:0.0}  目标 {4}{5}",
                    hp, armor, px, pz, thingsReadCount, nearestOnly ? "  [仅最近]" : "");
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.DrawString(head, fUi, bText, 22, 18);
                g.DrawString("F8 开关覆盖层   F9 仅最近目标", fSm, bText, 22, 46);
            }
        }

        struct DrawItem { public Thing T; public float Dist, Ang, Forward; public bool OnScreen; }

        void DrawMarkers(Graphics g, int W, int H, Font fSm)
        {
            float cx = W * 0.5f, cy = H * 0.5f;
            float halfFov = cfgFov * 0.5f * (float)Math.PI / 180f;
            float focal = cx / (float)Math.Tan(halfFov);

            List<DrawItem> on = new List<DrawItem>();
            List<DrawItem> off = new List<DrawItem>();
            foreach (Thing t in things)
            {
                float dx = t.X - px, dz = t.Z - pz;
                float dist = (float)Math.Sqrt(dx * dx + dz * dz);
                if (dist > cfgRange || dist < 0.35f) continue;
                float forward = dx * fx + dz * fz;
                // 实测：游戏画面右侧对应 bearing<yaw，故 right = sin(yaw-bearing)
                float right = dz * fx - dx * fz;
                float ang = (float)Math.Atan2(right, forward);
                DrawItem d = new DrawItem();
                d.T = t; d.Dist = dist; d.Ang = ang; d.Forward = forward;
                d.OnScreen = (forward > 0.05f && Math.Abs(ang) <= halfFov * 0.92f);
                if (d.OnScreen) on.Add(d); else off.Add(d);
            }
            on.Sort(delegate(DrawItem a, DrawItem b) { return a.Dist.CompareTo(b.Dist); });
            off.Sort(delegate(DrawItem a, DrawItem b) { return Math.Abs(a.Ang).CompareTo(Math.Abs(b.Ang)); });

            int limit = nearestOnly ? 1 : cfgMaxMarkers;
            int count = 0;

            using (Font fL = new Font("Microsoft YaHei", 9.5f, FontStyle.Bold))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Near;

                // ---------- 屏内目标：悬浮菱形 + 名称 ----------
                foreach (DrawItem d in on)
                {
                    if (count >= limit) break;
                    count++;
                    Color c = CatColors[d.T.Cat];
                    string label = d.T.Name;
                    if (cfgShowDistance) label += string.Format(CultureInfo.InvariantCulture, " {0:0.0}", d.Dist);

                    float sx = cx + focal * (float)Math.Tan(d.Ang);
                    float dy = d.T.Y - (py + 3.0f);
                    float sy = cy - focal * dy / Math.Max(d.Forward, 1.0f);
                    if (sy < 100) sy = 100;
                    if (sy > H - 70) sy = H - 70;
                    if (sx < 60) sx = 60;
                    if (sx > W - 60) sx = W - 60;
                    DrawTag(g, sx, sy, label, c, fL, sf);
                }

                // ---------- 屏外目标：左右边缘箭头，按角度深度的顺序纵向排开 ----------
                if (!nearestOnly)
                {
                    int slotsL = 0, slotsR = 0, maxOff = 8;
                    foreach (DrawItem d in off)
                    {
                        if (count >= limit || (slotsL + slotsR) >= maxOff) break;
                        count++;
                        bool rightSide = d.Ang > 0;
                        int slot = rightSide ? slotsR++ : slotsL++;
                        float ax = rightSide ? (W - 44) : 44;
                        float ay = 130 + slot * 30;
                        Color c = CatColors[d.T.Cat];
                        DrawArrow(g, ax, ay, rightSide, c);
                        string label = d.T.Name;
                        if (cfgShowDistance) label += string.Format(CultureInfo.InvariantCulture, " {0:0.0}", d.Dist);
                        SizeF sz = g.MeasureString(label, fL);
                        float tx = rightSide ? ax - 24 - sz.Width : ax + 24;
                        using (SolidBrush bg = new SolidBrush(Color.FromArgb(60, 0, 0, 0)))
                            g.FillRectangle(bg, tx - 3, ay - sz.Height * 0.5f - 1, sz.Width + 6, sz.Height + 2);
                        using (SolidBrush tb = new SolidBrush(c)) g.DrawString(label, fL, tb, tx, ay - sz.Height * 0.5f);
                    }
                }
            }
        }

        void DrawTag(Graphics g, float sx, float sy, string label, Color c, Font f, StringFormat sf)
        {
            SizeF sz = g.MeasureString(label, f);
            float tx = sx + 12, ty = sy - sz.Height * 0.5f;
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
                g.FillRectangle(bg, tx - 3, ty - 1, sz.Width + 6, sz.Height + 2);
            using (SolidBrush tb = new SolidBrush(c)) g.DrawString(label, f, tb, tx, ty);

            PointF[] diamond = new PointF[]
            {
                new PointF(sx, sy - 7), new PointF(sx + 7, sy), new PointF(sx, sy + 7), new PointF(sx - 7, sy)
            };
            using (SolidBrush db = new SolidBrush(c)) g.FillPolygon(db, diamond);
            using (Pen p = new Pen(Color.Black, 1.5f)) g.DrawPolygon(p, diamond);
        }

        void DrawArrow(Graphics g, float x, float y, bool rightSide, Color c)
        {
            PointF[] tri;
            if (rightSide)
                tri = new PointF[] { new PointF(x + 18, y), new PointF(x - 6, y - 16), new PointF(x - 6, y + 16) };
            else
                tri = new PointF[] { new PointF(x - 18, y), new PointF(x + 6, y - 16), new PointF(x + 6, y + 16) };
            using (SolidBrush b = new SolidBrush(c)) g.FillPolygon(b, tri);
            using (Pen p = new Pen(Color.Black, 1.5f)) g.DrawPolygon(p, tri);
        }
    }

    internal static class Program
    {
        [STAThread]
        static void Main()
        {
            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new RadarForm());
        }
    }
}
