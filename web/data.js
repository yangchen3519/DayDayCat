export const tags = {
  group: '课题组',
  company: '公司',
  sport: '运动',
  social: '聚会',
};

export const weekdays = ['一', '二', '三', '四', '五', '六', '日'];
const profiling = 'https://docs.nvidia.com/nsight-compute/ProfilingGuide/index.html';
const cuda = 'https://docs.nvidia.com/cuda/cuda-c-best-practices-guide/';
const training = [
  ['Occupancy 与 Warp 调度', '手算资源上限 · 口述发射链 · 指标验证',
    '20 分钟｜已知每 SM 有 65,536 个寄存器和 64 个 Warp 槽，CTA 为 256 线程，Warp 为 32 线程。分别计算 32 和 64 寄存器/线程时的最大驻留 CTA、Warp 和理论 Occupancy。假设忽略分配粒度和其他资源限制。\n\n25 分钟｜A、B 动态指令数及访存开销相同，均无 spilling，已测发射利用率为 60% 和 90%。口述 scoreboard、指令依赖、ILP 如何改变 eligible warps，并给出可以验证的假设。\n\n15 分钟｜核对 A 为 8 CTA / 64 Warp / 100%，B 为 4 CTA / 32 Warp / 50%。整理还需测量的指标，例如 eligible warps、issue slots 和 scoreboard stalls。', profiling],
  ['双依赖链的吞吐率上限', '写出吞吐约束 · 构造调度序列',
    '20 分钟｜假设每个调度器每周期最多发射一条指令，每个 Warp 交替发射两条独立依赖链，延迟分别为 8 与 4 周期。写出发射带宽和两条依赖链的吞吐约束。\n\n25 分钟｜求满吞吐需要的最小驻留 Warp 数，并构造 16 周期的可行调度。\n\n15 分钟｜修改 A 链延迟或可驻留 Warp 数，重新推导并核对单位。', profiling],
  ['访存合并与分段访问', '画地址映射 · 算事务数 · 设计对照实验',
    '20 分钟｜画出连续、跨步和未对齐访问的 Warp 地址分布，计算每种分布触及的对齐段数。\n\n20 分钟｜设计固定字节数的 CUDA 微基准，仅改变 stride 和起始偏移。\n\n20 分钟｜记录有效带宽与实际传输量，口述两者的差别。', cuda],
  ['Shared Memory Bank 冲突', '推导 Bank 索引 · 对照 tile padding',
    '20 分钟｜假设 32 个 Bank，分别计算 32×32 和 32×33 的 float tile 按列访问时每个线程命中的 Bank。\n\n25 分钟｜比较 padding 与转置映射，列出共享内存容量与 Occupancy 的权衡。\n\n15 分钟｜用一页纸记下广播访问这一边界情况。', cuda],
  ['Roofline 与算力利用率', '估算 FLOPs/Byte · 找拐点 · 核对口径',
    '20 分钟｜分别估算向量 AXPY 与 tiled GEMM 的算术强度。\n\n25 分钟｜给定算力峰值和 HBM 带宽，画 Roofline 并计算拐点。\n\n15 分钟｜口述缓存复用如何改变量测字节数，以及怎样定位实际瓶颈。', profiling],
  ['C++ 小练习 · Warp 发射模拟', '实现 ready cycle · 测试空拍 · 记录 IPC',
    '15 分钟｜定义每个 Warp 的下一条指令和依赖就绪周期。\n\n30 分钟｜实现每周期轮转选取一个 eligible warp 的模拟器。\n\n15 分钟｜用单 Warp 与四 Warp 的场景核对发射序列和空拍数。', profiling],
  ['一周复盘 · GPU 微架构', '闭卷口述 · 重做错题 · 记录追问',
    '20 分钟｜闭卷解释 resident、eligible 和 issued warps。\n\n25 分钟｜重做寄存器资源和吞吐上限各一道题，换一组输入。\n\n15 分钟｜记录三个追问，整理下周优先补的两项。', profiling],
  ['长上下文 Decode 的 KV Cache', '计算容量 · 估算吞吐 · 分析 GQA',
    '20 分钟｜按层数、KV heads、head dimension、精度、上下文与并发数计算 KV Cache 容量。\n\n25 分钟｜区分 Prefill 与 Decode，估算基于有效读带宽的吞吐上限。\n\n15 分钟｜讨论 GQA、量化和冷 KV 下沉的权衡。', 'https://arxiv.org/abs/2612.13607'],
  ['L1 / L2 / HBM 缓存微基准', '扫描工作集 · 区分延迟和带宽',
    '20 分钟｜设计指针追踪与并行读两种实验，分别观测延迟与吞吐。\n\n25 分钟｜扫描工作集大小和步长，预期各存储层次的曲线变化。\n\n15 分钟｜列出 TLB、预取和并发对结果的影响。', profiling],
  ['NoC 带宽与内存并发', '算链路负载 · 用 Little 定律估算在途请求',
    '20 分钟｜给定访问延迟、目标带宽与块大小，估算需要多少在途请求。\n\n25 分钟｜画出 SM 到 L2/HBM 的简化路径，标明可排队的位置和共享链路。\n\n15 分钟｜对比增加请求槽和增加链路带宽的收益。', cuda],
  ['MoE · 从访存到跨卡通信', '估算路由流量 · 检查专家热点',
    '20 分钟｜给定 Token 数、隐藏维度、top-k 和精度，估算 dispatch/combine 的通信字节。\n\n25 分钟｜构造一个专家负载均匀和一个存在热点的例子，比较带宽与尾延迟。\n\n15 分钟｜说明 batching 改变了哪些拐点。', null],
  ['SRAM 预算与存储设计空间', '列容量、Bank、队列参数 · 画 Pareto 前沿',
    '20 分钟｜为 Decode Attention 写出目标吞吐、面积约束与可调参数。\n\n25 分钟｜挑三种 SRAM、Bank 和请求队列组合，用可比口径估算吞吐与面积。\n\n15 分钟｜说明需要怎样用模拟或测量校准模型。', 'https://arxiv.org/abs/2612.09503'],
  ['C++ 小练习 · Cache 模型', '实现组相联 LRU · 对比访存轨迹',
    '15 分钟｜定义 Cache 行、组索引和替换状态。\n\n30 分钟｜实现 trace 驱动的组相联模型，用定长顺序和跨步轨迹比较命中率。\n\n15 分钟｜检查冷启动、容量与冲突失效。', null],
  ['模拟面试 · 端到端性能建模', '从 Workload 到瓶颈 · 用指标验证',
    '15 分钟｜选一个长上下文推理或 GEMM 例子，列出硬件参数和工作负载假设。\n\n25 分钟｜在白板推导性能上限，提出一种硬件或软件修改并量化收益。\n\n20 分钟｜自测追问，重点核对单位、适用边界和验证方法。', profiling],
];

export const dayKey = (date) => `${String(date.getFullYear()).padStart(4, '0')}-${String(date.getMonth() + 1).padStart(2, '0')}-${String(date.getDate()).padStart(2, '0')}`;

export function dateFromKey(key) {
  const [year, month, day] = key.split('-').map(Number);
  const date = new Date(2000, 0, 1, 12);
  date.setFullYear(year, month - 1, day);
  return date;
}

export function addDays(date, offset) {
  const result = new Date(date);
  result.setDate(result.getDate() + offset);
  return result;
}

export function shiftMonth(date, offset) {
  const first = new Date(date);
  first.setDate(1);
  first.setMonth(first.getMonth() + offset);
  const next = new Date(first);
  next.setMonth(next.getMonth() + 1, 0);
  first.setDate(Math.min(date.getDate(), next.getDate()));
  return first;
}

export function weekStart(date) {
  return addDays(date, -((date.getDay() + 6) % 7));
}

export function planFor(key, anchor) {
  const offset = (Date.parse(key) - Date.parse(anchor)) / 86_400_000;
  if (!Number.isInteger(offset) || offset < 0) return null;
  const [topic, preview, notes, reference] = training[offset % training.length];
  const weekday = dateFromKey(key).getDay();
  const start = weekday === 0 || weekday === 6 ? 10 * 60 : 19 * 60;
  return { id: `training-${key}`, date: key, start, end: start + 60, tag: 'company', title: `面试训练 · ${topic}`, preview, notes, reference };
}

export function eventsFor(key, state) {
  const generated = planFor(key, state.anchor);
  const events = Object.values(state.edits).filter((event) => event?.date === key);
  if (generated && !Object.hasOwn(state.edits, generated.id)) events.push(generated);
  return events.sort((first, second) => first.start - second.start || second.end - first.end);
}

// Assign simultaneous events to separate lanes. Later non-overlapping groups can use the full width again.
export function layoutEvents(events) {
  const layout = [];
  let cluster = [];
  let laneEnds = [];
  let clusterEnd = 0;
  function flush() {
    for (const item of cluster) layout.push({ ...item, columns: laneEnds.length });
    cluster = [];
    laneEnds = [];
  }
  for (const event of events) {
    if (event.start >= clusterEnd) flush();
    const index = laneEnds.findIndex((end) => end <= event.start);
    const lane = index === -1 ? laneEnds.length : index;
    cluster.push({ event, lane });
    laneEnds[lane] = event.end;
    clusterEnd = Math.max(clusterEnd, event.end);
  }
  flush();
  return layout;
}

export const curatedNews = [
  {
    title: 'N-gram PLE 尝试把嵌入参数放进 SSD', topic: '存储架构', source: 'arXiv · 论文', date: '2026-12-08',
    summary: '分层读取大型嵌入表，让部分参数访问与前几层计算重叠。',
    sections: [
      ['发生了什么', '论文用局部 N-gram 索引大型嵌入表，让多个 Transformer 层通过门控读取所需条目。原型把嵌入表放到 SSD，再尽量让读取与前几层的前向计算重叠。'],
      ['架构看点', '重点量化随机访问延迟、预取命中率和能够被计算覆盖的读取窗口。论文中的 SSD 服务结果来自原型，适合用作建模假设。'],
    ], url: 'https://arxiv.org/abs/2612.13575',
  },
  {
    title: 'TraCT 用 CXL 共享 KV Cache', topic: '推理系统', source: 'arXiv · 论文', date: '2026-12-08',
    summary: '把 Prefill 与 Decode 的 KV 交接和前缀复用放到机架共享内存。',
    sections: [
      ['发生了什么', 'TraCT 将 CXL 共享内存接入 vLLM，通过分层锁与软件管理的可见性协议协调不同主机访问同一份 KV。'],
      ['架构看点', '论文在 100 并发 ShareGPT 会话、1 Prefill 加 1 Decode 的配置下报告，相对 LMCache 平均首 Token 延迟降至约 1/2.6。比较 CXL 与网络传输时，值得同时测访问延迟、资源隔离和达标吞吐。'],
    ], url: 'https://arxiv.org/abs/2612.13607',
  },
  {
    title: 'HarnessArch 探索跨模拟器的架构设计', topic: '设计空间', source: 'arXiv · 论文', date: '2026-12-06',
    summary: '从自然语言需求生成模拟工作流，并用贝叶斯优化搜索候选配置。',
    sections: [
      ['发生了什么', '框架根据需求筛选架构和模拟器，生成可执行的探索工作流，再用模拟反馈修正流程并搜索参数。'],
      ['架构看点', '搜索效率可以用达到目标配置质量所需的评估次数衡量。吞吐、面积和功耗的判断仍依赖模拟器与成本模型的校准。'],
    ], url: 'https://arxiv.org/abs/2612.09503',
  },
];
