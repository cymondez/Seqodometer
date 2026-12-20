import Link from '@docusaurus/Link';
import useDocusaurusContext from '@docusaurus/useDocusaurusContext';
import Layout from '@theme/Layout';
import CodeBlock from '@theme/CodeBlock';
import styles from './index.module.css';

const FEATURES = [
  {
    tag: '零鎖死核心',
    title: '不綁定 ORM 與 DI 容器',
    desc: 'Abstractions 與核心引擎僅相依 .NET 10 BCL 與 System.Text.Json，可直接在 Console、Worker 或既有系統內啟動。',
  },
  {
    tag: '混合基數里程表',
    title: '數字 × 英文 × 自訂符號進位',
    desc: '以單一不可變雙射將 1-based 序號映射為任意基數組合，搭配靜態 {yyyy}-{seq} 雙軌樣板滿足各式編碼需求。',
  },
  {
    tag: '四階整棵取代',
    title: 'S → G → C → D 清晰覆蓋',
    desc: '範疇覆寫（S）、全域設定（G）、組態來源（C）與程式碼預設（D）嚴格採整棵取代，絕不發生殘留片段拼接錯亂。',
  },
  {
    tag: '並發與交易原子性',
    title: '共用交易回滾收回 ＋ 分散式鎖',
    desc: '在 EF Core 下可與業務單據共享 DbContext 交易，失敗自動回滾收回序號；跨實例支援可插拔分散式鎖與原生原子跳過。',
  },
];

const PACKAGES = [
  {
    name: 'Seqodometer.Abstractions',
    deps: '無外部相依（純 .NET 10）',
    desc: '定義窄介面埠、領域模型、多型片段 JSON 轉換器與結構化例外契約。',
    to: '/docs/architecture/overview',
  },
  {
    name: 'Seqodometer',
    deps: '僅相依 Abstractions',
    desc: '無狀態混合基數引擎、DFS 起始解析、四階解析器、防抖鎖與純 C# Runtime。',
    to: '/docs/architecture/odometer-model',
  },
  {
    name: 'Seqodometer.Extensions.DependencyInjection',
    deps: 'Microsoft.Extensions.*',
    desc: '提供可重複組合的 AddSeqodometer(...)、IConfiguration 橋接與 Scoped 鎖支援。',
    to: '/docs/guides/configuration-and-di',
  },
  {
    name: 'Seqodometer.EntityFrameworkCore',
    deps: 'EF Core Relational',
    desc: '不污染外部 ChangeTracker 的雙表倉儲橋接，支援跨資料庫通用非過濾唯一索引。',
    to: '/docs/guides/efcore-bridge',
  },
];

const PURE_CSHARP_SNIPPET = `using Seqodometer;

await using var runtime = SeqodometerRuntime.Create(o => o
    .ConfigureSequence("member", "M-{yyyy}-{seq:4}")
    .AddCodeSet("plant", "廠別", new SerialCodeSetMember("tpe", "TPE"))
    .DefineDispenser(new SerialDefinition
    {
        Name = "work-order",
        Segments =
        [
            new DateSegment("yyyyMMdd"), new LiteralSegment("-"),
            new FieldSegment("plant", InKey: true), new LiteralSegment("-"),
            DiskSegment.Alpha, DiskSegment.Digit, DiskSegment.Digit,
        ],
        Start = "A01",
    })
    .UseInMemoryStores());

var memberNo = await runtime.CodeGenerator.NextAsync("member"); // M-2026-0001
var dispenser = await runtime.DispenserFactory.GetAsync("work-order");
var woNo = await dispenser.NextAsync(new Dictionary<string, object?> { ["plant"] = "tpe" });`;

const DI_EFCORE_SNIPPET = `builder.Services.AddDbContext<AppDbContext>(opt =>
    opt.UseSqlite(connectionString));

builder.Services.AddSeqodometer(o => o
    .DefineSequence("invoice", "INV-{yyyy}{MM}-{seq:5}")
    .AddContextValue<MachineValueSource>("machine", "機器代號")
    .UseDistributedLock<RedisDistributedLock>(l => l.RequireDistributedLock = true)
    .UseDefinitionCache(TimeSpan.FromMinutes(2)))
    .AddSeqodometerEntityFrameworkCore<AppDbContext>();`;

export default function Home(): JSX.Element {
  const {siteConfig} = useDocusaurusContext();

  return (
    <Layout title={siteConfig.title} description={siteConfig.tagline}>
      <header className={styles.heroHorizon}>
        <div className={styles.sunGlow} aria-hidden="true" />
        <div className="container">
          <div className={styles.heroInner}>
            <div>
              <div className={styles.heroBadgeRow}>
                <span className={styles.heroPill}>.NET 10 (`net10.0`)</span>
                <span className={styles.heroPill}>零 ORM / DI 綁死</span>
                <span className={styles.heroPill}>黎明 Dawn × 黃昏 Dusk 主題</span>
              </div>
              <h1 className={styles.heroTitle}>
                <span className={styles.heroGradientText}>Seqodometer</span>
                <br />
                無狀態混合基數發號機
              </h1>
              <p className={styles.heroSubtitle}>
                為企業單據、工單與高併發分散式系統設計的輕量 `.NET 10` 發號與流水號套件。
                從純 C# 記憶體原型到 ASP.NET Core MVC + EF Core 共用交易回滾無縫銜接。
              </p>
              <div className={styles.heroActions}>
                <Link className={styles.btnDawnPrimary} to="/docs/getting-started/quick-start">
                  5 分鐘快速開始
                </Link>
                <Link className={styles.btnHorizonOutline} to="/docs/architecture/overview">
                  檢視架構與圖表
                </Link>
                <Link className={styles.btnHorizonOutline} to="/docs/reference/sample-mvc">
                  MVC 互動範例導覽
                </Link>
              </div>
              <div className={styles.themeTip}>
                點擊右上角太陽／月亮按鈕，隨時切換「黎明（Dawn）」與「黃昏（Dusk）」配色模式。
              </div>
            </div>

            <div className={styles.dialCard}>
              <div className={styles.dialHeader}>
                <span>work-order · 每日 × 機器代號分桶</span>
                <span>容量 26,000 / 桶</span>
              </div>
              <div className={styles.dialWindow}>
                <div className={styles.dialSegment}>
                  <span className={styles.dialValue}>20261106</span>
                  <span className={styles.dialLabel}>Date (yyyyMMdd)</span>
                </div>
                <span className={styles.dialSep}>-</span>
                <div className={styles.dialSegment}>
                  <span className={styles.dialValue}>TPE</span>
                  <span className={styles.dialLabel}>Field (plant)</span>
                </div>
                <span className={styles.dialSep}>-</span>
                <div className={styles.dialSegment}>
                  <span className={styles.dialValue}>M07</span>
                  <span className={styles.dialLabel}>InKey (machine)</span>
                </div>
                <span className={styles.dialSep}>-</span>
                <div className={`${styles.dialSegment} ${styles.dialWheel}`}>
                  <span className={styles.dialValue}>A 0 0 1</span>
                  <span className={styles.dialLabel}>Alpha + 3×Digit</span>
                </div>
              </div>
              <div className={styles.dialMeta}>
                <div><code>StructureHash</code> 固定寬度雜湊鎖定計數軌跡，修改純分隔文字不換號。</div>
                <div>同交易失敗自動 <code>Rollback</code> 收回序號，重試發出 <code>20261106-TPE-M07-A002</code> 零跳號。</div>
              </div>
            </div>
          </div>
        </div>
      </header>

      <main>
        <section className={styles.sectionBlock}>
          <div className="container">
            <div className={styles.sectionHeading}>
              <h2>為什麼選擇 Seqodometer？</h2>
              <p>將號段計算、四階設定繼承、分散式鎖與交易儲存徹底解耦的四個核心支柱。</p>
            </div>
            <div className={styles.grid4}>
              {FEATURES.map(item => (
                <article key={item.title} className={styles.featureCard}>
                  <span className={styles.featureTag}>{item.tag}</span>
                  <h3>{item.title}</h3>
                  <p>{item.desc}</p>
                </article>
              ))}
            </div>
          </div>
        </section>

        <section className={`${styles.sectionBlock} ${styles.sectionAlt}`}>
          <div className="container">
            <div className={styles.sectionHeading}>
              <h2>四個職責清晰的 NuGet 套件</h2>
              <p>只引用您需要的層級，從純核心執行期逐步擴展至 DI 與 EF Core。</p>
            </div>
            <div className={styles.grid4}>
              {PACKAGES.map(pkg => (
                <article key={pkg.name} className={styles.featureCard}>
                  <span className={styles.featureTag}>{pkg.deps}</span>
                  <h3><code>{pkg.name}</code></h3>
                  <p>{pkg.desc}</p>
                  <Link className={styles.pkgLink} to={pkg.to}>
                    深入了解 →
                  </Link>
                </article>
              ))}
            </div>
          </div>
        </section>

        <section className={styles.sectionBlock}>
          <div className="container">
            <div className={styles.sectionHeading}>
              <h2>雙重接入模式：純 C# 或 DI ＋ EF Core</h2>
              <p>單元測試與函式庫開發無需容器；Web 應用兩行流暢接入完整持久化與交易協調。</p>
            </div>
            <div className={styles.grid2}>
              <div>
                <h3>純 C# 無容器啟動</h3>
                <CodeBlock language="csharp">{PURE_CSHARP_SNIPPET}</CodeBlock>
              </div>
              <div>
                <h3>ASP.NET Core DI ＋ EF Core</h3>
                <CodeBlock language="csharp">{DI_EFCORE_SNIPPET}</CodeBlock>
              </div>
            </div>
          </div>
        </section>
      </main>
    </Layout>
  );
}
