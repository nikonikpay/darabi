// Browser preview only (the app never loads this file and it is not shipped): a stand-in host with demo readings shaped like a real machine,
// so the interface can be designed and checked in a plain browser. The band says "demo data" on every page while it is in use.
let strings = null, emitRef = null, started = false;
const T0 = Date.now();

const node = (id, kind, name, sensors, parent = null) => ({ id, kind, name, vendor: "Unknown", parent, sensors: sensors.map(([p, n, k, u, r]) => ({ id: `${id}#${p}`, name: n, kind: k, unit: u, role: r })) });
const CORES = Array.from({ length: 16 }, (_, i) => i + 1);
const HW = [
  node("amdcpu/0", "Cpu", "AMD Ryzen 9 3950X", [
    ["temperature/2", "Core (Tctl/Tdie)", "Temperature", "Celsius", "CpuTctlTdie"], ["temperature/3", "CCD1 (Tdie)", "Temperature", "Celsius", "CpuCcdTemp"], ["temperature/4", "CCD2 (Tdie)", "Temperature", "Celsius", "CpuCcdTemp"],
    ["load/0", "CPU Total", "Load", "Percent", "CpuTotalLoad"], ["clock/avg", "Cores (Average)", "Clock", "MegaHertz", "CpuCoreClockAverage"], ["clock/eff", "Cores (Average Effective)", "Clock", "MegaHertz", "CpuEffectiveClockAverage"],
    ["power/0", "Package", "Power", "Watt", "CpuPackagePower"], ["voltage/0", "Core (SVI2 TFN)", "Voltage", "Volt", "CpuVcore"],
    // Each core's own clock, effective clock and load, as LibreHardwareMonitor names them (the sensors page folds them into families).
    ...CORES.flatMap((c) => [["clock/" + c, `Core #${c}`, "Clock", "MegaHertz", "CpuCoreClock"], ["clock/e" + c, `Core #${c} (Effective)`, "Clock", "MegaHertz", "CpuEffectiveClock"],
      ["load/" + c, `CPU Core #${c}`, "Load", "Percent", "CpuThreadLoad"]])]),
  node("gpu-nvidia/0", "Gpu", "NVIDIA GeForce RTX 3090", [
    ["temperature/0", "GPU Core", "Temperature", "Celsius", "GpuCoreTemp"], ["temperature/2", "GPU Hot Spot", "Temperature", "Celsius", "GpuHotSpotTemp"], ["temperature/3", "GPU Memory Junction", "Temperature", "Celsius", "GpuVramTemp"],
    ["load/0", "GPU Core", "Load", "Percent", "GpuLoad3D"], ["clock/0", "GPU Core", "Clock", "MegaHertz", "GpuCoreClock"], ["clock/4", "GPU Memory", "Clock", "MegaHertz", "GpuMemoryClock"],
    ["power/0", "GPU Package", "Power", "Watt", "GpuPower"], ["voltage/0", "GPU Core", "Voltage", "Volt", "GpuVoltage"], ["control/1", "GPU Fan 1", "Control", "Percent", "GpuFanPercent"],
    ["fan/1", "GPU Fan 1", "Fan", "Rpm", "GpuFanRpm"], ["smalldata/1", "GPU Memory Used", "SmallData", "Megabyte", "GpuVramUsed"], ["smalldata/2", "GPU Memory Total", "SmallData", "Megabyte", "GpuVramTotal"],
    ["pcie/total", "PCIe Errors (Total)", "Count", "None", "GpuPcieErrorTotal"], ["pcie/175", "PCIe Receiver Errors", "Count", "None", "GpuPcieErrorCounter"],
    ["pcie/176", "PCIe Bad TLP Count", "Count", "None", "GpuPcieErrorCounter"], ["pcie/94", "PCIe Replay Count", "Count", "None", "GpuPcieRetryCounter"]]),
  node("memory/ram", "Memory", "Total Memory", [["data/0", "Memory Used", "Data", "Gigabyte", "RamUsed"], ["data/1", "Memory Available", "Data", "Gigabyte", "RamFree"], ["load/0", "Memory", "Load", "Percent", "RamLoad"]]),
  node("lpc/nct6798d", "Motherboard", "Nuvoton NCT6798D", [["temperature/0", "CPU Socket", "Temperature", "Celsius", "BoardTemp"], ["temperature/1", "Chipset", "Temperature", "Celsius", "ChipsetTemp"],
    ["fan/0", "CPU Fan", "Fan", "Rpm", "BoardFan"], ["fan/1", "Chassis Fan #1", "Fan", "Rpm", "BoardFan"], ["voltage/0", "+12V", "Voltage", "Volt", "BoardVoltage"], ["voltage/9", "Vcore", "Voltage", "Volt", "None"]]),
  node("nvme/0", "Storage", "Samsung SSD 980 PRO 1TB", [["temperature/0", "Temperature", "Temperature", "Celsius", "StorageTemp"], ["load/0", "Used Space", "Load", "Percent", "StorageUsedSpace"],
    ["throughput/0", "Read Rate", "Throughput", "BytesPerSecond", "StorageReadRate"], ["throughput/1", "Write Rate", "Throughput", "BytesPerSecond", "StorageWriteRate"]]),
  node("hdd/1", "Storage", "WDC WD20PURZ-85GU6Y0", [["temperature/0", "Temperature", "Temperature", "Celsius", "StorageTemp"], ["load/0", "Used Space", "Load", "Percent", "StorageUsedSpace"]]),
  node("nic/eth", "Network", "Ethernet", [["throughput/0", "Download Speed", "Throughput", "BytesPerSecond", "NetDownload"], ["throughput/1", "Upload Speed", "Throughput", "BytesPerSecond", "NetUpload"], ["load/0", "Network Utilization", "Load", "Percent", "NetUtilization"]]),
];
const BASE = {
  "Core (Tctl/Tdie)": 52, "CCD1 (Tdie)": 47, "CCD2 (Tdie)": 45, "CPU Total": 13, "Cores (Average)": 3780, "Cores (Average Effective)": 1612, Package: 71, "Core (SVI2 TFN)": 1.2,
  "GPU Core": 49, "GPU Hot Spot": 63, "GPU Memory Junction": 68, "GPU Memory": 9752, "GPU Package": 124, "GPU Fan 1": 30, "GPU Memory Used": 2560, "GPU Memory Total": 24576,
  "Memory Used": 18.5, "Memory Available": 45.4, Memory: 29, "CPU Socket": 44, Chipset: 58, "CPU Fan": 1310, "Chassis Fan #1": 820, "+12V": 12.1, Vcore: null,
  Temperature: 41, "Used Space": 63, "Read Rate": 1200000, "Write Rate": 380000, "Download Speed": 30400000, "Upload Speed": 204800, "Network Utilization": 3,
};
for (const c of CORES) { BASE[`Core #${c}`] = 3600 + c * 37; BASE[`Core #${c} (Effective)`] = 400 + ((c * 523) % 1700); BASE[`CPU Core #${c}`] = 2 + ((c * 7) % 23); }
Object.assign(BASE, { "PCIe Errors (Total)": 54, "PCIe Receiver Errors": 52, "PCIe Bad TLP Count": 2, "PCIe Replay Count": 0 });
const hist = new Map(), st = new Map();
function reading(n, s, k) {
  let b = BASE[s.name]; if (s.name === "GPU Core" && s.kind === "Clock") b = 1695; if (s.name === "GPU Core" && s.kind === "Load") b = 11; if (s.name === "GPU Core" && s.kind === "Voltage") b = 0.744;
  if (s.name === "GPU Fan 1" && s.kind === "Fan") b = 1302; if (n.id === "hdd/1" && s.name === "Temperature") b = 36;
  if (b === null || b === undefined) return null;
  if (s.kind === "Count") return b;   // counters do not wave
  const wave = Math.sin(k / 7 + s.id.length) * 0.08 + (Math.random() - 0.5) * 0.04;
  return s.unit === "Volt" ? +(b * (1 + wave / 6)).toFixed(3) : b * (1 + wave);
}
function snapshot() {
  const k = Math.round((Date.now() - T0) / 2000), r = [], s = [];
  for (const n of HW) for (const x of n.sensors) {
    const v = reading(n, x, k); r.push([x.id, v, v === null ? "Missing" : "Ok"]);
    if (!hist.has(x.id)) hist.set(x.id, []);
    const sec = Math.round((Date.now() - T0) / 1000) + 600; hist.get(x.id).push([sec, v]);
    if (v !== null) { const a = st.get(x.id) || [v, v, v, 0]; a[0] = Math.min(a[0], v); a[2] = Math.max(a[2], v); a[3]++; a[1] += (v - a[1]) / a[3]; st.set(x.id, a); s.push([x.id, a[0], a[1], a[2]]); }
  }
  emitRef("snapshot", { t: Date.now(), r, s });
}
function seed() {   // ten minutes of history so the chart has something to draw
  for (const n of HW) for (const x of n.sensors) { const arr = []; for (let i = 0; i < 300; i++) { arr.push([i * 2, reading(n, x, i - 300)]); } hist.set(x.id, arr); }
}

// Windows tools (browser preview only): a page file Windows manages on C:, a short hosts file.
const demoVm = () => ({ ramMb: 65536, managed: true, pending: null, inUse: [{ path: "C:\\pagefile.sys", sizeMb: 9728, usedMb: 412, peakMb: 1880 }], settings: [],
  drives: [{ name: "C:", label: "", freeMb: 312000, totalMb: 952000 }, { name: "D:", label: "Data", freeMb: 1210000, totalMb: 1907000 }] });
const DEMO_HOSTS = "# Copyright (c) 1993-2009 Microsoft Corp.\n#\n# This is a sample HOSTS file used by Microsoft TCP/IP for Windows.\n\n127.0.0.1       localhost\n::1             localhost\n";
const TESTS = ["Test_Cpu_Matrix", "Test_Memory_Pattern", "Test_Storage_Sequential", "Test_Cpu_Cycle", "Test_Memory_Sequence", "Test_Gpu_Cycle", "Test_Storage_Daily", "Test_System_Daily", "Test_Storage_Random4k", "Test_Network_Latency", "Test_Gpu_Steady", "Test_Gpu_Variable", "Test_Gpu_Pulse", "Test_Gpu_Thermal", "Test_Gpu_Vram", "Test_Gpu_Render", "Test_Power_Combined", "Test_Windows_Sfc", "Test_Windows_Dism", "Test_Storage_Smart"];
// The presets of the cycle tests, as the host sends them (prefix of the choice's string key, values).
const PRESETS = { Test_Cpu_Cycle: ["Test_CpuPreset_", ["full", "instructions", "transient", "custom"]], Test_Memory_Sequence: ["Test_MemPreset_", ["bandwidth", "heat", "quick", "extreme", "spike", "margin", "custom"]],
  Test_Gpu_Cycle: ["Test_GpuPreset_", ["full", "transient", "memory", "custom"]] };
const OUT = ["Passed", "Passed", "Running", "NotRun"];
// A running session for the live monitor: test 3 of 6 (storage), and the log lines such a run writes.
const tests = () => ({
  running: true, canStart: false, incomplete: null, blocked: null, profileNote: null,
  profiles: [["Quick", 23], ["Standard", 82], ["Transient", 58], ["Everyday", 58], ["Ram10", 10], ["Bsod", 67], ["OsStorage", 10]].map(([k, m]) => ({ id: k.toLowerCase(), name: strings[`Profile_${k}`], minutes: m })),
  current: { id: "storage.sequential", name: strings.Test_Storage_Sequential, index: 3, total: 6, percent: 0.46, status: strings.Test_Status_Running, outcome: "Running", outcomeText: strings.Test_Outcome_Running, startedAt: T0 - 27000 },
  repeatModes: ["Once", "Count", "Unlimited"].map((m) => ({ value: m, label: strings[`Test_Repeat_${m}`] })),
  rows: TESTS.map((k, i) => ({ id: k, name: strings[k], selected: i < 6, duration: "60", repeat: "Once", count: "1",
    options: PRESETS[k] ? [{ key: "preset", label: strings.Test_Option_Preset, kind: "Choice", value: PRESETS[k][1][0], choices: PRESETS[k][1].map((v) => ({ value: v, label: strings[`${PRESETS[k][0]}${v}`] })) }]
      : k === "Test_System_Daily" ? [{ key: "cycleMinutes", label: strings.Test_Option_CycleMinutes, kind: "Integer", value: "60", choices: null }]
      : i === 1 ? [{ key: "mb", label: strings.Test_Option_MemoryMb, kind: "Integer", value: "0", choices: null }] : i === 2 ? [{ key: "drive", label: strings.Test_Option_Drive, kind: "Choice", value: "C:\\", choices: [{ value: "C:\\", label: "C:\\ (Samsung SSD 980 PRO)" }, { value: "D:\\", label: "D:\\ (WDC WD20PURZ)" }] }] : [],
    error: null, outcome: i < 3 ? OUT[i] : "NotRun", outcomeText: strings[`Test_Outcome_${i < 3 ? OUT[i] : "NotRun"}`], percent: i < 2 ? 1 : i === 2 ? 0.46 : 0,
    status: i === 2 ? strings.Test_Status_Running : "", errors: null, detail: i === 0 ? "matrix 256x256 FP64 on 32 threads; measured CPU load avg 99.6 % (min 98.1); package 142 W max; Tctl 81.4 °C max" : null })),
});
// Specification cards as the host builds them (the owner's machine's values, for the design only).
const R = (label, value, more = false) => ({ label, value, more });
// The AI page as it read on the owner's machine (RTX 3090, 64 GB), with the 4B model measured there.
function demoAi() {
  const m = (id, name, params, size, tier, mode, need, extra = {}) => ({ id, name, params, quant: "Q4_K_M", size, license: "Apache-2.0", moe: params.includes("("), tier: strings[tier],
    purpose: strings[`Ai_Purpose_${extra.p}`], context: 40960, fit: { mode, need, share: extra.share || 100, tight: !!extra.tight, ceiling: extra.ceiling || null, maxContext: extra.ctx || null },
    cpuFits: true, downloaded: !!extra.gpu, partial: null, transfer: null, gpu: extra.gpu || null, cpu: extra.cpu || null });
  const run = (gen, genRaw, prompt) => ({ gen, genRaw, prompt, at: "1405/07/08 03:36", detail: "Qwen3 4B Q4_K_M · llama.cpp b11265 Vulkan" });
  return { machine: { gpu: "NVIDIA GeForce RTX 3090", vram: "24 GB", bandwidth: "936 GB/s", ram: "64 GB", ramFree: "41.2 GB" },
    runtime: { ready: true, build: "b11265", size: "0.03 GB", transfer: null }, busy: false, downloading: null, error: null, running: null, recommended: "qwen3.8-27b",
    models: [m("qwen3.5-0.8b", "Qwen3.5 0.8B", "0.8B", "0.78 GB", "Ai_Tier_Tiny", "Gpu", "1.3 GB", { p: "Qwen35_08", ceiling: "1138 tok/s", ctx: 262144 }),
      m("qwen3-4b", "Qwen3 4B", "4B", "2.33 GB", "Ai_Tier_Small", "Gpu", "3.39 GB", { p: "Qwen3_4", ceiling: "376 tok/s", ctx: 40960, gpu: run("195 tok/s", 194.8, "6882 tok/s"), cpu: run("9.6 tok/s", 9.6, "156 tok/s") }),
      m("qwen3-14b", "Qwen3 14B", "14B", "8.38 GB", "Ai_Tier_Medium", "Gpu", "9.5 GB", { p: "Qwen3_14", ceiling: "104 tok/s", ctx: 40960 }),
      m("gpt-oss-20b", "gpt-oss 20B", "21B (3.6B)", "11.28 GB", "Ai_Tier_Moe", "Gpu", "11.9 GB", { p: "GptOss20", ceiling: "293 tok/s", ctx: 131072 }),
      m("qwen3.8-27b", "Qwen3.8 27B", "27B", "17.67 GB", "Ai_Tier_Large", "Gpu", "18.4 GB", { p: "Qwen38_27", ceiling: "49 tok/s", ctx: 64000 }),
      m("qwen3.6-35b-a3b", "Qwen3.6 35B-A3B", "35B (3B)", "19.02 GB", "Ai_Tier_Moe", "Gpu", "19.6 GB", { p: "Qwen36_35", ceiling: "327 tok/s", ctx: 158000, tight: true })],
    generative: demoGen() };
}
// The generative kinds as the host judges them for the same card (24 GB, NVIDIA).
// The programs page as the host would answer it for the demo machine (Ryzen 9 3950X, 64 GB, RTX 3090 24 GB).
function demoApps() {
  const cat = (id, name) => ({ id, name: strings[`Soft_Category_${id}`] || name });
  const tier = (kind, ram, vram, gpu, cpu, met, scaleKey) => ({ kind, ram, vram, cores: null, rt: false, gpu, cpu, met, suits: strings[scaleKey] || "" });
  const app = (id, name, vendor, category, icon, mono, color, level, next, missing, tiers, purposeKey, source) =>
    ({ id, name, vendor, category, icon, mono, color, level, label: level ? (tiers.length === 1 ? "Meets" : level) : "Below", next, missing, tiers, purpose: strings[purposeKey] || "", note: null, source, gpuNeed: "Dedicated", suits: tiers.find((x) => x.kind === level)?.suits ?? null });
  return {
    machine: { cpu: "AMD Ryzen 9 3950X 16-Core Processor", cores: 16, threads: 32, ram: 63.9, gpu: "NVIDIA GeForce RTX 3090", vram: 24, rt: true },
    categories: [cat("Visualization"), cat("Rendering"), cat("Architecture"), cat("Civil"), cat("Animation"), cat("Video"), cat("Graphics")],
    apps: [
      app("lumion", "Lumion Pro 2026", "Lumion", "Visualization", "lumion.png", "Lu", "#1f4e8c", "HighEnd", null, [], [tier("Minimum", 16, 6, "GTX 1060 · RX 580 · G3DMark 8,000+", "PassMark single-thread 2,200+", true, "Soft_Scale_Visualization_Minimum"), tier("Recommended", 32, 10, "RTX 3060 · RX 6700 XT · G3DMark 14,000+", "PassMark single-thread 2,600+", true, "Soft_Scale_Visualization_Recommended"), tier("HighEnd", 64, 16, "RTX 3090 · RX 6800 XT · G3DMark 22,000+", "PassMark single-thread 3,000+", true, "Soft_Scale_Visualization_HighEnd")], "Soft_Purpose_Lumion", "lumion.com/requirements"),
      app("d5", "D5 Render", "Dimension 5", "Visualization", "d5render.png", "D5", "#6a3df0", "Recommended", "HighEnd", ["RAM: 128 GB needed, 63.9 GB here"], [tier("Minimum", null, 4, "GTX 1060 · RX 6400 · Arc A3", null, true, "Soft_Scale_Visualization_Minimum"), tier("Recommended", 32, 8, "RTX 3060 (Ti)", "Core i5-11400 · Ryzen 3 5300G", true, "Soft_Scale_Visualization_Recommended"), tier("HighEnd", 128, 24, "RTX 3090", "Core i9-13900K · Ryzen 9 7950X", false, "Soft_Scale_Visualization_HighEnd")], "Soft_Purpose_D5", "d5render.com/post/system-requirements-for-d5-render"),
      app("vantage", "Chaos Vantage", "Chaos", "Visualization", null, "Va", "#e0303a", "Minimum", null, [], [tier("Minimum", 8, null, "NVIDIA RTX · AMD RX 6000+ (DXR)", null, true, "Soft_Scale_Visualization_Minimum")], "Soft_Purpose_Vantage", "docs.chaos.com (Vantage system requirements)"),
      app("revit", "Revit 2026", "Autodesk", "Architecture", null, "R", "#1d6fb8", "Recommended", "HighEnd", ["RAM: 64 GB needed, 63.9 GB here"], [tier("Minimum", 16, 4, "DirectX 11 · Shader Model 5", null, true, "Soft_Scale_Revit_Min"), tier("Recommended", 32, 4, null, null, true, "Soft_Scale_Revit_Rec"), tier("HighEnd", 64, 4, null, null, false, "Soft_Scale_Revit_High")], "Soft_Purpose_Revit", "autodesk.com (System requirements for Revit 2026)"),
      app("premiere", "Premiere Pro 2025", "Adobe", "Video", null, "Pr", "#2a1466", "HighEnd", null, [], [tier("Minimum", 8, 2, null, "Intel 6th gen · Ryzen 1000+ (AVX2)", true, "Soft_Scale_Video_Minimum"), tier("Recommended", 16, 8, null, null, true, "Soft_Scale_Hd"), tier("HighEnd", 32, 8, null, null, true, "Soft_Scale_4k")], "Soft_Purpose_Premiere", "helpx.adobe.com/premiere-pro/system-requirements.html"),
    ],
  };
}

function demoGen() {
  const g = (id, name, params, min, full, fit, p, extra = {}) => ({ id, name, params, min: `${min} GB`, full: `${full} GB`, nvidiaOnly: !!extra.nv, license: extra.lic || null,
    runtime: extra.rt || "ComfyUI", source: extra.src || "", purpose: strings[`AiGen_Purpose_${p}`], note: extra.note ? strings[`AiGen_Note_${extra.note}`] : null, fit, block: null });
  return [
    { media: "Image", suggested: "qwen-image-2.1", models: [g("qwen-image-2.1", "Qwen-Image 2.1", "7B + 8B", 6, 24, "Full", "QwenImage", { src: "unsloth.ai/docs/models/qwen-image-2.1" }),
      g("flux.2-klein-4b", "FLUX.2 [klein] 4B", "4B", 8, 13, "Full", "FluxKlein", { lic: "Apache-2.0", src: "help.bfl.ai" })] },
    { media: "Video", suggested: "minimax-h3", models: [g("minimax-h3", "MiniMax H3", "33B", 12, 24, "Full", "MiniMaxH3", { lic: "MiniMax Community", src: "blog.comfy.org", note: "H3" }),
      g("ltx-2.5", "LTX-2.5", "", 16, 32, "Reduced", "Ltx", { nv: true, src: "ltx.io" }), g("wan2.2-ti2v-5b", "Wan 2.2 TI2V 5B", "5B", 8, 24, "Full", "Wan5b", { lic: "Apache-2.0", src: "github.com/Wan-Video/Wan2.2" })] },
    { media: "Audio", suggested: "qwen3-tts-1.7b", models: [g("minimax-music-3", "MiniMax Music 3", "8B + 0.6B", 8, 32, "Reduced", "MiniMaxMusic", { nv: true, rt: "Python (CUDA)", note: "Linux" }),
      g("qwen3-tts-1.7b", "Qwen3-TTS 1.7B", "1.7B", 6, 8, "Full", "QwenTts", { lic: "Apache-2.0", rt: "Python · ComfyUI" })] },
    { media: "Mesh", suggested: "pixal3d", models: [g("pixal3d", "Pixal3D", "", 16, 24, "Full", "Pixal3d", { nv: true, note: "Linux" }), g("trellis.2-4b", "TRELLIS.2 4B", "4B", 12, 24, "Full", "Trellis2", { nv: true, lic: "MIT", note: "Linux" }),
      g("hunyuan3d-2.1", "Hunyuan3D 2.1", "", 10, 29, "Reduced", "Hunyuan3d", { nv: true, note: "Hunyuan" })] },
  ];
}

const DEMO_SPECS = {
  Cpu: [{ title: "پردازنده", rows: [R("نام", "AMD Ryzen 9 3950X 16-Core Processor"), R("سازنده", "Amd"), R("هسته / رشته", "16 / 32"), R("فرکانس پایه", "3501 MHz"), R("سوکت", "AM4"),
      R("خانواده / مدل / استپینگ", "Family 23 (17h) · Model 113 (71h) · Stepping 0", true), R("میکروکد", "0x8701030", true), R("فرکانس باس", "100 MHz", true)] },
    { title: "حافظهٔ نهان (Cache)", rows: [R("L1 داده", "16 × 32 KB"), R("L1 دستورالعمل", "16 × 32 KB"), R("L2", "16 × 512 KB"), R("L3", "4 × 16 MB"), R("مجموع L3", "64 MB"), R("چیدمان L3", "16-way, 64 B line", true)] },
    { title: "قابلیت‌ها", rows: [R("مجموعه دستورالعمل‌ها", "SSE, SSE2, SSE3, SSSE3, SSE4.1, SSE4.2, POPCNT, AES-NI, PCLMULQDQ, AVX, AVX2, FMA3, BMI1, BMI2, LZCNT, SHA"), R("مجازی‌سازی در BIOS", "بله"), R("SLAT", "بله", true)], note: "مجموعه دستورالعمل‌ها همان‌طور که برنامه روی همین CPU و همین ویندوز قابل استفاده یافت." }],
  Memory: [{ title: "RAM", rows: [R("کل حافظه", "64 GB"), R("ماژول‌ها", "2 × 32 GB"), R("نوع", "DDR4"), R("سرعت فعلی", "2133 MT/s"), R("پروفایل منطبق با این سرعت", "JEDEC 2133"), R("وضعیت XMP", "غیرفعال"), R("پروفایل‌های XMP ماژول‌ها", "XMP 1: 4000 MT/s"), R("ولتاژ", "1.20 V"), R("ECC", "خیر")] },
    { title: "DIMM_A2 (BANK 1)", rows: [R("سازنده", "G Skill Intl"), R("پارت‌نامبر", "F4-4000C18-32GTZR"), R("اندازه", "32 GB"), R("تعداد رنک", "2"), R("سرعت فعلی", "2133 MT/s"), R("ساختار چیپ‌ها", "x8, 16 Gb, 4 bank groups", true), R("نسخهٔ XMP", "2.0", true)],
      table: { headers: ["پروفایل", "MT/s", "CL-RCD-RP-RAS", "tRC", "V"], rows: [["XMP 1", "4000", "18-22-22-42", "64", "1.40"], ["JEDEC 2666", "2666", "19-19-19-43", "61", "1.20"], ["JEDEC 2400", "2400", "17-17-17-39", "55", "1.20"], ["JEDEC 2133", "2133", "15-15-15-35", "49", "1.20"]], highlight: 3 },
      note: "از SPD خود ماژول خوانده شده. پروفایل مشخص‌شده همانی است که سرعتش با سرعت فعلی رم یکی است؛ تایمینگ در حال استفاده خوانده نمی‌شود." }],
  Gpu: [{ title: "کارت گرافیک", rows: [R("نام", "NVIDIA GeForce RTX 3090"), R("سازندهٔ کارت", "PNY"), R("VRAM", "24 GB"), R("معماری", "Ampere"), R("هسته‌های پردازشی (CUDA)", "10496"), R("پهنای باس حافظه", "384 bit")] },
    { title: "اتصال", rows: [R("لینک PCIe فعلی", "PCIe 4.0 x16 (16 GT/s)"), R("حداکثر لینک PCIe", "PCIe 4.0 x16 (16 GT/s)"), R("Resizable BAR", "غیرفعال (BAR1 256 MB)"), R("محل PCI", "00000000:0B:00.0", true)] },
    { title: "درایور و فریم‌ور", rows: [R("نسخه‌ی درایور", "32.0.16.1062"), R("VBIOS", "94.02.42.00.A7"), R("حداکثر فرکانس هسته", "2100 MHz"), R("حداکثر فرکانس حافظه", "9751 MHz")] }],
};
const DEMO_LOG = [
  ["12:40:02", null, "Info", "Log_Session_Start", ["6"]],
  ["12:40:02", "cpu.matrix", "Info", "Log_Test_Start", ["1", "6", "@Test_Cpu_Matrix", "60"]],
  ["12:40:02", "cpu.matrix", "Step", "Log_CpuMatrix_Start", ["32", "64"], "C[i,j] = Σk A[i,k]·B[k,j]   check: FNV-1a(bits of every C[i,j]) == expected[set]   FLOPs = 2·n³ per product"],
  ["12:40:07", "cpu.matrix", "Step", "Log_CpuMatrix_Progress", ["412880", "84.6", "0"]],
  ["12:41:02", "cpu.matrix", "Info", "Log_Whea", ["0"], "System log, provider Microsoft-Windows-WHEA-Logger, since 12:40:02"],
  ["12:41:02", "cpu.matrix", "Info", "Log_Test_End", ["@Test_Cpu_Matrix", "@Test_Outcome_Passed", "0"], "matrix load 64x64, 4 fixed input sets, every product checked in full against a precomputed checksum; threads=32; iterations=4955120; 84.6 GFLOPS (FP64, scalar)"],
  ["12:41:02", "memory.pattern", "Info", "Log_Test_Start", ["2", "6", "@Test_Memory_Pattern", "60"], "sizeMb=0"],
  ["12:41:09", "memory.pattern", "Step", "Log_Mem_Allocated", ["24576", "384"], "reserve = max(2 GiB, RAM / 10);  budget = free RAM − reserve"],
  ["12:41:13", "memory.pattern", "Step", "Log_Mem_Pass", ["1", "walking-1 bit 0", "walking-1 bit 1", "0"], "for every 64 MiB block: count(bytes ≠ pattern[p−1]); fill(pattern[p])"],
  ["12:42:09", "memory.pattern", "Info", "Log_Test_End", ["@Test_Memory_Pattern", "@Test_Outcome_Passed", "0"]],
  ["12:42:09", "storage.sequential", "Info", "Log_Test_Start", ["3", "6", "@Test_Storage_Sequential", "60"], "drive=C:\, fileMb=1024"],
  ["12:42:09", "storage.sequential", "Step", "Log_Storage_File", ["C:\\", "1024"], "CreateNew, FILE_FLAG_NO_BUFFERING | FILE_FLAG_WRITE_THROUGH | DELETE_ON_CLOSE"],
  ["12:42:14", "storage.sequential", "Step", "Log_Storage_SeqPass", ["1", "2140", "3380"], "MB/s = bytes / seconds / 1e6;  every 1 MiB block read back == seeded random data"],
].map(([at, test, level, key, args, formula]) => ({ at, test, level, key, args, formula: formula || null }));
const BENCH = [["Bench_Cpu_Single", "Cpu"], ["Bench_Cpu_Multi", "Cpu"], ["Bench_Memory", "Memory"], ["Bench_Storage", "Storage"], ["Bench_Gpu_SceneD3D", "Gpu"], ["Bench_Gpu_Rt", "Gpu"], ["Bench_Gpu_Ai", "Gpu"], ["Bench_Net_Internet", "Network"]];
const bench = () => ({ running: false, queue: "", canRunSelected: true, overclocked: ["Cpu"], alias: "",
  rows: BENCH.map(([k, c], i) => ({ id: k, name: strings[k], component: c, selected: i === 0 || i === 3, duration: "60", durations: [60, 180, 600], percent: i < 2 ? 100 : 0, status: i < 2 ? strings.Bench_Status_CompletedAt.replace("{0}", "01:40") : "", active: false, options: [], tags: i === 5 ? [strings.Test_Option_RayTracing] : [],
    numbers: { detail: null, metrics: i === 0 ? [{ name: strings.Bench_Cpu_Gflops, value: "21.40 GFLOPS" }]
      : i === 1 ? [{ name: strings.Bench_Cpu_Gflops, value: "412 GFLOPS" }, { name: strings.Bench_Cpu_PerThread, value: "12.9 GFLOPS" }] : [],
      more: i === 0 ? [{ name: strings.Bench_Cpu_ClockPeak, value: "4650 MHz" }, { name: strings.Bench_Cpu_TempMax, value: "71.0 °C" }] : i === 1 ? [{ name: strings.Bench_Cpu_Power, value: "142 W" }] : [] },
    best: i === 4 ? { name: strings.Bench_Gpu_Fps, value: "318 FPS", at: "1405/07/02 21:14" } : null,
    compared: i === 0 ? { now: { name: strings.Bench_Cpu_Gflops, value: "21.40 GFLOPS", at: "1405/07/06 14:20" }, previous: { name: strings.Bench_Cpu_Gflops, value: "20.70 GFLOPS", at: "1405/07/01 11:02" }, change: 3.38, saved: true }
      : i === 1 ? { now: { name: strings.Bench_Cpu_Gflops, value: "412 GFLOPS", at: "1405/07/06 14:22" }, previous: { name: strings.Bench_Cpu_Gflops, value: "421 GFLOPS", at: "1405/07/01 11:05", metrics: demoDetail("421 GFLOPS", false, "", false).metrics }, change: -2.14, saved: false } : null,
    checkup: i === 1 ? DEMO_FINDINGS.cpu() : null,
    peers: i === 0 ? demoLast() : i === 1 ? demoPeers(false) : i === 3 ? { total: 0, beaten: null, mineIndex: null, from: 0, around: [], mine: null, part: null } : null })) });
// A comparison list as the shop would publish it (made-up models and numbers, for the design only).
const PEERS = [["AMD Ryzen 9 7950X", 905, 6, 14], ["Intel Core i9-14900K", 861, 4, 9], ["AMD Ryzen 9 5950X", 520, 5, 11], ["AMD Ryzen 9 3950X", 405, 3, 7], ["Intel Core i7-12700K", 398, 8, 20],
  ["AMD Ryzen 7 5800X", 301, 7, 12], ["Intel Core i5-13400F", 262, 12, 31], ["AMD Ryzen 5 5600", 214, 9, 18], ["Intel Core i5-10400", 151, 6, 9], ["Intel Core i3-10100", 88, 3, 4]];
function demoGap(mine, v) {
  const r = v / mine, lead = r > 1, x = lead ? r : 1 / r, pct = (x - 1) * 100;
  const text = pct < 0.5 ? "≈" : x >= 1.995 ? `${x < 9.95 ? x.toFixed(1) : Math.round(x)}×` : `${pct < 9.95 ? pct.toFixed(1) : Math.round(pct)}%`;
  return { text, lead, equal: pct < 0.5 };
}
// The case a slow machine meets: every model in the list is faster, so the standing says how far the nearest one is ahead.
function demoLast() {
  const around = [["AMD Ryzen 9 9900X", 3.06, "3.8×"], ["13th Gen Intel Core i7-13700KF", 2.09, "2.6×"]].map(([part, v, g]) => ({ part, oc: false, value: `${v} GFLOPS`, best: `${v} GFLOPS`, systems: 1, runs: 1, diff: -70, gap: { text: g, lead: true, equal: false }, local: true, same: false }));
  return { total: 2, beaten: 0, mineIndex: 2, from: 0, around, mine: "0.82 GFLOPS", part: "AMD Ryzen 5 PRO 3400G with Radeon Vega Graphics", oc: false };
}
function demoPeers(all) {
  const mine = 412, rows = PEERS.map(([part, v, systems, runs], k) => ({ part, oc: k === 1, value: `${v} GFLOPS`, best: `${Math.round(v * 1.04)} GFLOPS`, systems, runs, diff: (mine - v) / v * 100, gap: demoGap(mine, v), local: k === 8, name: k === 2 ? "Saeed" : null, same: k === 3, references: k === 0 ? 2 : 0 }));
  const mineIndex = rows.filter((r) => r.diff < 0).length, from = Math.max(0, mineIndex - 3);
  return all ? { name: strings.Bench_Cpu_Multi, metric: strings.Bench_Cpu_Gflops, higherIsBetter: true, mine: "412 GFLOPS", part: "AMD Ryzen 9 3950X", mineIndex, beaten: rows.length - mineIndex, built: "2026/09/29", rows }
    : { total: rows.length, beaten: rows.length - mineIndex, mineIndex, from, around: rows.slice(from, mineIndex + 3), mine: "412 GFLOPS", part: "AMD Ryzen 9 3950X", oc: false };
}
const spec = (pairs) => pairs.map(([k, value]) => ({ name: strings[k], value }));
const demoDetail = (value, oc, at, hybrid) => ({ value, oc, at,
  metrics: { results: spec([["Bench_Cpu_PerThread", hybrid ? "31.6 GFLOPS" : "12.9 GFLOPS"]]),
    conditions: spec([["Bench_Threads", hybrid ? "32" : "32"], ["Bench_Cpu_Clock", hybrid ? "4820 MHz" : "3950 MHz"], ...(hybrid ? [["Bench_Cpu_PClock", "5500 MHz"], ["Bench_Cpu_EClock", "4300 MHz"]] : []),
      ["Bench_Cpu_Power", hybrid ? "283 W" : "142 W"], ["Bench_Cpu_Vcore", "1.312 V"], ["Bench_Cpu_TempAvg", hybrid ? "88.4 °C" : "71.2 °C"], ["Bench_Cpu_TempMax", hybrid ? "100 °C" : "78.0 °C"]]) },
  part: spec(hybrid ? [["Spec_Cores", "8 P + 16 E (24)"], ["Spec_Threads", "32"], ["Spec_RatedClock", "3.00 GHz"], ["Spec_Socket", "LGA1700"]] : [["Spec_Cores", "16"], ["Spec_Threads", "32"], ["Spec_RatedClock", "3.50 GHz"], ["Spec_Socket", "AM4"]]),
  system: spec([["Spec_Memory", hybrid ? "32 GB (2×16 GB) 6400 MT/s" : "64 GB (2×32 GB) 3200 MT/s"], ["Spec_Board", hybrid ? "ASUS ROG MAXIMUS Z790 HERO" : "ASUS TUF GAMING X570-PLUS"], ["Spec_Bios", "1402 (2025-11-03)"], ["Spec_Os", "Windows 11 Pro 26200"]]) });
const CURVE = [[1020, 0.725], [1080, 0.725], [1140, 0.731], [1200, 0.737], [1260, 0.75], [1320, 0.762], [1380, 0.775], [1440, 0.787], [1500, 0.8], [1560, 0.818], [1620, 0.837], [1680, 0.856], [1740, 0.875], [1800, 0.9], [1860, 0.931], [1920, 0.962], [1965, 0.993], [1995, 1.025]];
const form = { core: "165", memory: "0", lockClock: true, maxClock: "1905", setPower: false, power: "350", manualFan: false, fan: "60", profileName: "", coreValue: 165, capValue: 1905 };
const tuning = () => ({
  hasDevice: true, unavailable: "", devices: ["NVIDIA GeForce RTX 3090"], device: 0, name: "NVIDIA GeForce RTX 3090",
  ranges: "آفست هسته ‎-1000..1000 MHz‎   ·   آفست حافظه ‎-2000..6000 MHz‎   ·   توان ‎100..365 W‎ (پیش‌فرض ‎350 W‎)   ·   ۲ فن، ‎30..100 %‎", otherGpus: "", status: "",
  live: [["Tuning_Live_Core", "1695 MHz"], ["Tuning_Live_Memory", "9751 MHz"], ["Tuning_Live_Voltage", "0.743 V"], ["Tuning_Live_Temperature", "55 °C"], ["Tuning_Live_Power", "136 W"], ["Tuning_Live_Fan", "30 %"]].map(([k, v]) => ({ label: strings[k], value: v })),
  liveClock: 1695, liveVolt: 0.743, form, sceneTests: [], rules: { game: "بازی شب", apps: [{ exe: "Lumion.exe", name: "Lumion", profile: "آندرولت 2026-09-27 01:40" }] },
  limits: { hasCore: true, hasMemory: true, hasPower: true, hasFan: true, coreMin: -1000, coreMax: 1000, memoryMin: -2000, memoryMax: 6000, powerMin: 100, powerMax: 365, fanMin: 30, fanMax: 100, clockMax: 3100, clockMin: 300 },
  curve: CURVE.map(([clock, volt]) => ({ clock, volt })), curveInfo: "۱۸ نقطهٔ اندازه‌گیری‌شده · ‎0.725–1.025 V‎ · تا ‎1995 MHz‎ · اندازه‌گیری ‎2026-09-27 01:36‎",
  curveEstimate: "برآورد از نقاط اندازه‌گیری‌شده: در ‎1905 MHz‎ حدود ‎0.875 V‎ (کارخانه: ‎0.954 V‎)", curveStatus: "",
  busy: false, percent: 0, stepTitle: "", stepSettings: "", stepLoad: "", result: "آندرولت پیدا شد: همان فرکانس و کارایی حالت کارخانه با توان یا دمای کمتر.\nکارخانه: ‎1950 MHz · 348 W · 71 °C · 12174 Gop/s‎  ←  تنظیم‌شده: ‎1905 MHz · 291 W · 64 °C · 12020 Gop/s‎",
  log: [{ step: 1, kind: "اندازه‌گیری", settings: "حالت کارخانه", result: "1950 MHz · 348 W · 71 °C · 12174 Gop/s", clean: true, problem: null },
    { step: 2, kind: "آزمایش", settings: "هسته ‎+90 MHz‎ · سقف ‎1950 MHz‎", result: "1950 MHz · 331 W · 69 °C · 12160 Gop/s", clean: true, problem: null },
    { step: 3, kind: "آزمایش", settings: "هسته ‎+240 MHz‎ · سقف ‎1950 MHz‎", result: "1950 MHz · 302 W · 66 °C · 12011 Gop/s", clean: false, problem: "نتیجهٔ غلط" }],
  profiles: [{ index: 0, name: "آندرولت 2026-09-27 01:40", kind: "Undervolt", kindText: "آندرولت", created: "2026-09-27 01:40", summary: "هسته ‎+165 MHz‎ · سقف ‎1905 MHz‎", evidence: "کارخانه: ‎1950 MHz · 348 W · 71 °C‎  ←  تنظیم‌شده: ‎1905 MHz · 291 W · 64 °C‎" },
    { index: 1, name: "بازی شب", kind: "Manual", kindText: "دستی", created: "2026-09-26 22:10", summary: "هسته ‎+90 MHz‎ · حافظه ‎+500 MHz‎ · توان ‎330 W‎ · فن ‎65 %‎", evidence: "" }],
  memory: [{ label: "DIMM_A2 · CMK64GX4M2E3200C16", value: "تنظیم‌شده ‎3200 MT/s‎ · ماژول طبق SMBIOS ‎3200 MT/s‎" }, { label: "DIMM_B2 · CMK64GX4M2E3200C16", value: "تنظیم‌شده ‎3200 MT/s‎ · ماژول طبق SMBIOS ‎3200 MT/s‎" }],
});
const reports = () => ({ status: "", making: false, canCompare: false,
  items: [{ id: "a1", title: "1405/07/05  01:12", badge: "Passed", verdict: strings.Reports_Verdict_Passed, summary: "۶ آزمون · ۶ موفق · ۰ ناموفق · ۰ انجام‌نشده", selected: false, kind: "TestSession" },
    { id: "b2", title: "1405/07/04  18:40", badge: "Benchmark", verdict: strings.Reports_Verdict_Benchmark, summary: "پردازنده — تک‌رشته · ذخیره‌سازی (ترتیبی و تصادفی، بدون کش)", selected: false, kind: "Benchmark" },
    { id: "c3", title: "1405/07/02  11:05", badge: "Failed", verdict: strings.Reports_Verdict_Failed, summary: "۱۴ آزمون · ۱۲ موفق · ۱ ناموفق · ۱ انجام‌نشده", selected: false, kind: "TestSession" }] });
const sections = () => [
  { title: strings.Tuning_Cpu ?? "پردازنده", rows: [{ label: "Name", value: "AMD Ryzen 9 3950X 16-Core Processor" }, { label: "Cores / threads", value: "16 / 32" }, { label: "Socket", value: "AM4" }] },
  { title: "کارت گرافیک", rows: [{ label: "Name", value: "NVIDIA GeForce RTX 3090" }, { label: "Driver", value: "32.0.15.6094" }, { label: "VRAM", value: "24 GB" }] },
  { title: "مادربرد و بایوس", rows: [{ label: "Board", value: "ASUSTeK ROG STRIX X570-E GAMING" }, { label: "BIOS", value: "4602 (2023-07-11)" }] },
  { title: "ذخیره‌سازی", rows: [{ label: "Samsung SSD 980 PRO 1TB", value: "NVMe · 1000 GB · Healthy" }, { label: "WDC WD20PURZ-85GU6Y0", value: "SATA · 2000 GB · Healthy" }] },
  { title: "سیستم‌عامل", rows: [{ label: "OS", value: "Microsoft Windows 11 Pro 10.0.26200" }, { label: "Architecture", value: "64-bit" }] },
];

// Tweaks as the host lists them (ids and groups from TweakCatalog), with a made-up registry state for the preview.
const TWEAKS = [["restorePoint", "Essential", "RestorePoint", 1], ["tempFiles", "Essential", "TempFiles", 1], ["activityHistory", "Essential", "ActivityHistory"], ["consumerFeatures", "Essential", "ConsumerFeatures"],
  ["telemetry", "Essential", "Telemetry"], ["location", "Essential", "Location"], ["deliveryOptimization", "Essential", "DeliveryOptimization"], ["widgets", "Essential", "Widgets"], ["gameDvr", "Essential", "GameDvr"],
  ["endTask", "Essential", "EndTask"], ["wpbt", "Essential", "Wpbt"], ["backgroundApps", "Advanced", "BackgroundApps"], ["classicMenu", "Advanced", "ClassicMenu"], ["copilot", "Advanced", "Copilot"],
  ["storageSense", "Advanced", "StorageSense"], ["visualFx", "Advanced", "VisualFx"], ["ipv4First", "Advanced", "Ipv4First"], ["teredo", "Advanced", "Teredo"], ["utcClock", "Advanced", "UtcClock"]];
const PREFS = ["DarkTheme", "BingSearch", "FileExtensions", "HiddenFiles", "MouseAcceleration", "StickyKeys", "TaskbarCenter", "TaskbarSearch", "TaskView", "Snapping", "GameMode", "VerboseLogon", "BsodDetails", "LongPaths"];
const tweakState = new Map([["telemetry", "Applied"], ["consumerFeatures", "Applied"], ["gameDvr", "Partial"], ["DarkTheme", "Applied"], ["FileExtensions", "Applied"], ["TaskbarCenter", "Applied"], ["Snapping", "Applied"], ["GameMode", "Applied"]]);
let demoUpdate = "Default", demoPause = null;
const tweaks = () => ({ busy: false, update: demoUpdate, pausedUntil: demoPause,presets: { standard: ["restorePoint", "tempFiles", "activityHistory", "consumerFeatures", "telemetry", "location", "deliveryOptimization", "widgets", "gameDvr", "endTask", "wpbt"], minimal: ["restorePoint", "consumerFeatures", "telemetry", "wpbt"] },
  tweaks: [...TWEAKS.map(([id, group, k, action]) => ({ id, group, name: strings[`Tweak_${k}`], note: strings[`Tweak_${k}_Note`], state: action ? "Unknown" : id === "teredo" ? "Unknown" : tweakState.get(id) || "NotApplied", action: !!action, canUndo: !action, restart: ["widgets", "wpbt", "classicMenu", "copilot", "visualFx", "ipv4First", "utcClock"].includes(id) })),
    ...PREFS.map((k) => ({ id: k, group: "Preference", name: strings[`Pref_${k}`], note: strings[`Pref_${k}_Note`], state: tweakState.get(k) || "NotApplied", action: false, canUndo: true, restart: false }))],
  dns: { providers: [["cloudflare", "1.1.1.1", "1.0.0.1"], ["google", "8.8.8.8", "8.8.4.4"], ["quad9", "9.9.9.9", "149.112.112.112"], ["shecan", "178.22.122.100", "185.51.200.2"], ["electro", "78.157.42.100", "78.157.42.101"], ["403", "10.202.10.202", "10.202.10.102"]].map(([id, ...servers]) => ({ id, servers })),
    adapters: [{ name: "Ethernet", servers: ["192.168.1.1"], provider: "auto" }] } });

import { overlay, frames } from "./demo-overlay.js";

const DEMO_KEYS = { quickSearch: "Ctrl+Alt+F", fileSearch: "Ctrl+Alt+Shift+F", wheel: "Alt+~", colorPick: "Shift+Win+C", overlayToggle: "Alt+O", overlayMove: "Alt+M", overlayLayout: "Alt+U", overlayPreset: "Alt+P", overlayMenu: "Alt+I" };
let demoKeys = DEMO_KEYS;

// Checkup findings shaped as the host sends them, for the demo machine (a Ryzen 9 3950X and an RTX 3090).
const finding = (code, level, measures, extra = {}) => ({ level, levelName: strings[`Check_Level_${level}`], title: strings[`Check_${code}`], text: strings[`Check_${code}_Text`],
  hint: extra.hint ? strings[`Check_Hint_${extra.hint}`] : null, subject: extra.subject ?? null, measures: measures.map(([k, value]) => ({ name: strings[`Check_M_${k}`], value })) });
const DEMO_FINDINGS = {
  setup: () => [finding("PowerPlanOk", "Good", [["MaxState", "100 %"]]), finding("RamXmpOn", "Good", [["RamNow", "3200 MT/s"], ["RamXmp", "3200 MT/s"]]),
    finding("DriveSlotLimited", "Note", [["SlotGen", "Gen 3"], ["CardGen", "Gen 4"], ["CardWidth", "x4"]], { subject: "Samsung SSD 980 PRO 1TB" })],
  cpu: () => [finding("BenchWithPeers", "Good", [["Mine", "412 GFLOPS"], ["Median", "405 GFLOPS"], ["Systems", "7"], ["Diff", "+1.7 %"]], { subject: strings.Bench_Cpu_Multi }),
    finding("CpuHeatOk", "Good", [["TempMax", "78 °C"], ["Power", "142 W"]], { hint: "PowerSteady" })],
  gpu: () => [finding("GpuHotspotGap", "Attention", [["HotspotGap", "27 °C"], ["TempMax", "74 °C"], ["HotspotMax", "101 °C"]], { subject: "NVIDIA GeForce RTX 3090" }),
    finding("GpuPowerLimited", "Note", [["TimeShare", "96 %"], ["PowerLimit", "350 W"], ["Power", "347 W"]], { subject: "NVIDIA GeForce RTX 3090" }),
    finding("GpuLinkOk", "Good", [["LinkGen", "Gen 4"], ["LinkWidth", "x16"]], { subject: "NVIDIA GeForce RTX 3090" })],
};

// A worn laptop battery, a connection whose DNS does not answer, and the game mode's services, for the pages that show them.
const demoBattery = { name: "DELL 0XYZ12", maker: "SMP", healthPercent: 78.4, designMwh: 56000, fullMwh: 43900, lostMwh: 12100, cycles: 412, chargePercent: 64.2, charging: false, discharging: true, onMains: false, rateMw: 14600, voltageMv: 11520 };
let demoSite = { hasKey: true, busy: false, error: null, api: "www.dfmrendering.com", checkedAt: "2026/10/03 11:20", unsent: 7, status: { version: "1.0.0", key: "ok", open: false, reports: 14, runs: 212, pending: 3 } };
let gameOn = false;
const GAME = [["wuauserv", "Network", "Windows Update", true, true], ["UsoSvc", "Network", "Update Orchestrator Service", true, true], ["BITS", "Network", "Background Intelligent Transfer Service", true, false],
  ["DoSvc", "Network", "Delivery Optimization", true, true], ["DiagTrack", "Network", "Connected User Experiences and Telemetry", true, true], ["MapsBroker", "Network", "Downloaded Maps Manager", true, false],
  ["WerSvc", "Network", "Windows Error Reporting Service", true, false], ["WSearch", "Background", "Windows Search", true, true], ["SysMain", "Background", "SysMain", true, true], ["Spooler", "Background", "Print Spooler", false, true]]
  .map(([name, group, display, chosen, running]) => ({ name, group, display, chosen, running, present: name !== "MapsBroker" }));
const demoGame = () => ({ on: gameOn, busy: false, held: gameOn ? GAME.filter((x) => x.chosen && x.present && x.name !== "DoSvc").map((x) => x.name) : [], results: [],
  services: GAME.map((x) => ({ ...x, note: strings[`GameBoost_Svc_${x.name}`], running: x.present ? (gameOn && x.chosen && x.name !== "DoSvc" ? false : x.running) : null, disabled: x.present ? gameOn && x.chosen && x.name !== "DoSvc" : null, error: null })) });

// Lights and fans, as an OpenRGB with a RAM kit, a graphics card and a board with two addressable headers, and a board with three fan outputs, would answer.
const DEMO_LAPTOP = ((q) => q.has("laptop") ? { brand: q.get("laptop") || null } : null)(new URLSearchParams(location.search));   // ?laptop=ASUS
let rgbOn = false, rgbMakers = [], fanSet = {}, fanProfile = "auto"; const fanCustom = [];
const rgbMode = (i, name, color, speed = false, bright = false) => ({ index: i, name, color, speed, brightness: bright, speedNow: 60, brightnessNow: 100 });
const RGB_DEVICES = () => [
  { index: 0, kind: "Memory", name: "Corsair Vengeance RGB RT", vendor: "Corsair", location: "I2C: SMBus 0x19", leds: 10, active: 0, color: "#ff2bd6", colors: Array(10).fill("#ff2bd6"), zones: [{ index: 0, name: "DRAM", leds: 10, min: 10, max: 10, resizable: false }],
    modes: [rgbMode(0, "Direct", true), rgbMode(1, "Static", true), rgbMode(2, "Rainbow Wave", false, true, true), rgbMode(3, "Breathing", true, true, true)] },
  { index: 1, kind: "Graphics", name: "ASUS ROG STRIX RTX 3090", vendor: "ASUS", location: "I2C: NVAPI", leds: 3, active: 0, color: "#00e5ff", colors: Array(3).fill("#00e5ff"), zones: [{ index: 0, name: "Logo", leds: 3, min: 3, max: 3, resizable: false }],
    modes: [rgbMode(0, "Direct", true), rgbMode(1, "Static", true), rgbMode(2, "Rainbow Wave", false, true, true), rgbMode(3, "Breathing", true, true, true)] },
  { index: 2, kind: "Motherboard", name: "ASUS ROG STRIX X570-E", vendor: "ASUS", location: "HID: Aura", leds: 44, active: 0, color: "#fdd400", colors: Array(44).fill("#fdd400"), zones: [{ index: 0, name: "Back I/O", leds: 4, min: 4, max: 4, resizable: false },
    { index: 1, name: "Addressable Header 1", leds: 16, min: 0, max: 120, resizable: true }, { index: 2, name: "Addressable Header 2", leds: 24, min: 0, max: 120, resizable: true }],
    modes: [rgbMode(0, "Direct", true), rgbMode(1, "Static", true), rgbMode(2, "Rainbow Wave", false, true, true), rgbMode(3, "Breathing", true, true, true)] },
  { index: 3, kind: "Cooler", name: "AMD Wraith Prism", vendor: "AMD", location: "HID", leds: 16, active: 0, color: "#00e676", colors: Array(16).fill("#00e676"), zones: [{ index: 0, name: "Ring", leds: 16, min: 16, max: 16, resizable: false }], modes: [rgbMode(0, "Direct", true)] },
  { index: 4, kind: "Keyboard", name: "Razer Huntsman Elite", vendor: "Razer", location: "HID", leds: 18, active: 0, color: "#2979ff", colors: Array(18).fill("#2979ff"),
    ledNames: ["Key: Esc", "Key: F1", "Key: F2", "Key: F3", "Key: Q", "Key: W", "Key: E", "Key: R", "Key: A", "Key: S", "Key: D", "Key: F"],
    zones: [{ index: 0, name: "Keyboard", leds: 12, min: 12, max: 12, resizable: false, width: 4, matrix: [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11] }, { index: 1, name: "Underglow", leds: 6, min: 6, max: 6, resizable: false }], modes: [rgbMode(0, "Direct", true)] },
  { index: 5, kind: "Mouse", name: "Razer Mamba Elite", vendor: "Razer", location: "HID", leds: 8, active: 0, color: "#ff5a00", colors: Array(8).fill("#ff5a00"), zones: [{ index: 0, name: "Mouse", leds: 8, min: 8, max: 8, resizable: false }], modes: [rgbMode(0, "Direct", true)] },
];
const rgbLooks = new Map(); let rgbReport = false; const shieldMenu = { firewall: true, antivirus: true }; const shieldState = { fwOn: false, avStopped: false };
const PALETTES = [["sunset", ["#ff512f", "#f09819", "#dd2476"]], ["fire", ["#ff0000", "#ff7a00", "#ffd400"]], ["ocean", ["#00e5ff", "#0072ff", "#0a2fff"]], ["ice", ["#e0f7ff", "#00b4ff", "#2979ff"]], ["forest", ["#00e676", "#00a651", "#b8e000"]], ["aurora", ["#00e676", "#00e5ff", "#8e44ff"]], ["neon", ["#ff00cc", "#3333ff", "#00f0ff"]], ["candy", ["#ff2bd6", "#ffd1f0", "#8ee8ff"]], ["royal", ["#8e44ff", "#2979ff", "#ffd400"]], ["lava", ["#ff0000", "#7a00ff", "#ff7a00"]]].map(([id, colors]) => ({ id, colors }));
const rgbState = (error = null) => ({ found: true, connected: rgbOn, error, makers: rgbMakers, running: rgbOn ? [] : ["ASUS Armoury Crate / Aura", "Corsair iCUE"], modeNames: rgbOn ? ["Direct", "Comet", "Meteor"] : [], effects: ["Static", "Flow", "Breathing", "Rainbow", "Cycle", "Flash", "Random", "Chase", "Music", "Screen"], report: rgbOn && rgbReport ? { effect: "Rainbow", native: 2, simulated: 2, skipped: [] } : null, palettes: PALETTES, devices: rgbOn ? RGB_DEVICES().map((d) => ({ ...d, builtIn: !!DEMO_LAPTOP && d.kind === "Keyboard", key: `${d.vendor}|${d.name}|${d.location}`, perLed: d.leds > 0, shown: rgbLooks.get(d.index) ?? rgbLooks.get(-1) ?? null })) : [] });
const FAN_NAMES = [["CPU Fan", 1180], ["Chassis Fan #1", 760], ["Chassis Fan #2", 690]];
const fansState = () => ({ supported: true, error: null, floor: 20, pumpFloor: 60, guard: 85, cpu: 54, gpu: 61, profile: fanProfile, profiles: { builtin: ["auto", "silent", "standard", "performance", "full"], custom: fanCustom },
  presets: { silent: [[30, 20], [50, 25], [65, 40], [75, 65], [85, 100]], standard: [[30, 30], [50, 40], [65, 60], [75, 80], [85, 100]], performance: [[30, 45], [45, 60], [60, 80], [70, 100]], full: [[20, 100], [100, 100]] },
  channels: FAN_NAMES.map(([name, rpm], i) => { const s = fanSet[`f${i}`] || { mode: "auto", manual: 50, source: "cpu", points: [[30, 30], [50, 40], [65, 60], [75, 80], [85, 100]] };
    return { id: `f${i}`, name, boardName: name, kind: i === 0 ? "cpu" : "case", wired: true, part: "Nuvoton NCT6798D", percent: s.mode === "manual" ? s.manual : 42 + i * 3, rpm, held: s.mode !== "auto", mode: s.mode, manual: s.manual, source: s.source, points: s.points, min: 20, max: 100 }; }) });

// The graphics card's fan chart, as an RTX 3090 (fans from 30 to 100 %) would answer.
const gpuFanPresets = { silent: [[30, 20], [50, 25], [65, 40], [75, 65], [85, 100]], standard: [[30, 30], [50, 40], [65, 60], [75, 80], [85, 100]], performance: [[30, 45], [45, 60], [60, 80], [70, 100]], full: [[20, 100], [100, 100]] };
let gpuFan = { mode: "auto", source: "core", points: gpuFanPresets.standard }, gpuFanProfile = "auto"; const gpuFanCustom = [];
const gpuFanState = () => ({ supported: true, error: null, name: "NVIDIA GeForce RTX 3090", min: 30, max: 100, coreGuard: 85, hotGuard: 100, core: 58, hot: 71, percent: gpuFan.mode === "curve" ? 55 : 30, held: gpuFan.mode === "curve" ? 55 : null,
  mode: gpuFan.mode, source: gpuFan.source, profile: gpuFanProfile, points: gpuFan.points, profiles: { builtin: ["auto", "silent", "standard", "performance", "full"], custom: gpuFanCustom }, presets: gpuFanPresets });

const msgs = [{ id: 2, title: "تخفیف ویژهٔ کارت‌های گرافیک", body: "این هفته روی کارت‌های سری RTX 40 تخفیف ویژه داریم. برای دیدن فهرست روی دکمه بزنید.", link: "https://www.dfmrendering.com/shop/", at: "2026-10-10T08:30:00Z", read: false },
  { id: 1, title: "به‌روزرسانی درایور", body: "درایور تازهٔ کارت گرافیک منتشر شد؛ از بخش درایورها بررسی کنید.", link: null, at: "2026-10-05T10:00:00Z", read: true }];
const demoIo = [{ drive: "D:\\", last: Date.now() - 2 * 864e5, count: 2 }];
export async function call(m, p, emit) {
  emitRef = emit;
  strings ??= await (await fetch("js/demo-strings.json")).json();
  if (!started) { started = true; seed(); setTimeout(snapshot, 50); setInterval(() => { snapshot(); frames(emit); }, 2000); }
  if (m.startsWith("overlay.")) return overlay(m, p, HW, strings, emit);
  switch (m) {
    case "keys.state": return { keys: demoKeys };
    case "keys.set": demoKeys = { ...demoKeys, [p.name]: p.value }; return { keys: demoKeys };
    case "keys.reset": demoKeys = { ...demoKeys, ...Object.fromEntries(p.names.map((n) => [n, DEMO_KEYS[n]])) }; return { keys: demoKeys };
    case "app.boot": return { language: "fa", rtl: true, strings, version: "demo", laptop: DEMO_LAPTOP, staff: !new URLSearchParams(location.search).has("client"), serviceNumber: "S-1405-0042", interval: 2, paused: false,
      contact: { sales: "09197588700", support: "09197588701", office: "021-41139", email: "info@dfmrendering.com", hours: "Contact_Hours", address: "Contact_Address", postcode: "1571837738" },
      provider: { state: "Ready", text: strings.Status_Provider_Ready.replace("{0}", "۴۱۲"), count: 412 }, banner: null,
      units: { Celsius: "°C", MegaHertz: "MHz", Percent: "%", Volt: "V", Ampere: "A", Watt: "W", WattHour: "Wh", Rpm: "RPM", Gigabyte: "GB", Megabyte: "MB", BytesPerSecond: "B/s", Seconds: "s", Hertz: "Hz", None: "" } };
    case "app.hardware": return HW;
    case "app.navReady": return true;
    case "latency.state": case "latency.start": return { running: false, done: true, error: null, left: 0, part: 1, lost: 0, verdict: "Bad", drivers: [
      { file: "usbvideo.sys", name: "USB Video Class Driver", company: "Microsoft Corporation", version: "10.0.26100.10248", area: "camera", max: 5.65, over: 36, state: "Bad" },
      { file: "nvlddmkm.sys", name: "NVIDIA Windows Kernel Mode Driver", company: "NVIDIA Corporation", version: "32.0.16.2101", area: "gpu", max: 1.38, over: 2, state: "Fair" },
      { file: "tcpip.sys", name: "TCP/IP Driver", company: "Microsoft Corporation", version: "10.0.26100.10068", area: "net", max: 0.34, over: 0, state: "Good" }] };
    case "dup.state": case "dup.find": return { running: false, step: "", part: 0, done: true, seen: 48210, unreadable: 3, total: 2, wasted: 4831838208, groups: [
      { size: 2147483648, files: [{ path: "D:\\Films\\trip.mp4", date: "1404/05/02" }, { path: "D:\\Desktop old\\trip (1).mp4", date: "1404/08/11" }, { path: "E:\\Backup\\trip.mp4", date: "1405/01/20" }] },
      { size: 5242880, files: [{ path: "D:\\Photos\\IMG_2041.jpg", date: "1405/02/02" }, { path: "D:\\Photos\\New folder\\IMG_2041.jpg", date: "1405/03/09" }] }] };
    case "trend.get": { const m = (l) => l.map((a, i) => a && ({ key: `1405-0${i + 5}`.replace(/0(\d\d)$/, "$1"), avg: a, n: 40 + i, days: 9 })).filter(Boolean), sr = (kind, part, l, state = "Steady", change = 0) => ({ kind, part, state, change, from: "1405-05", to: "1405-10", months: m(l) });
      const cpu = "AMD Ryzen 9 3950X", gpu = "NVIDIA GeForce RTX 3090", ssd = "Samsung SSD 980 PRO 1TB";
      return { since: "2026-08-01", days: 120, series: [sr("cpu-load", cpu, [71, 72.4, null, 76, 78.2, 80.1], "Worse", 9.1), sr("cpu-idle", cpu, [43, 44, 43.5, 45, 46, 46.2]), sr("fan-cpu", cpu, [1510, 1500, 1490, 1500, 1480, 1475]), sr("gpu-load", gpu, [74, 74, 73, 75, 74, 73]), sr("drive", ssd, [48, 47, 46, 44, 43, 41], "Better", -7), sr("life", ssd, [97, 97, 97, 96, 96, 96])] }; }
    case "diag.state": return { findings: ["Motherboard 'ASUS ROG STRIX X570-E GAMING': 1 sensor(s) without a role: 'Temperature #7'", "Storage 'WDC WD20PURZ-85GU6Y0': no used space sensor"],
      notes: ["Storage 'Samsung Portable SSD T7': 'Composite Temperature' reads 0 all the time: the device does not report it (a drive behind a USB bridge gives no temperature)"], polled: true, logs: "D:\\Mazesta-Test\\Data\\logs" };
    case "sys.state": return { power: { hibernate: true, fastStartup: true }, vm: demoVm(), hosts: { path: "C:\\Windows\\System32\\drivers\\etc\\hosts", backup: true } };
    case "sys.hibernate": await new Promise((r) => setTimeout(r, 500)); return { power: { hibernate: p.on, fastStartup: p.on }, error: null };
    case "sys.pagefile": await new Promise((r) => setTimeout(r, 500)); return { vm: { ...demoVm(), pending: p.mode === "custom" ? `${p.drive} ${p.initial}–${p.maximum} MB` : strings.Tools_Vm_Managed } };
    case "hosts.read": return { path: "C:\\Windows\\System32\\drivers\\etc\\hosts", text: DEMO_HOSTS, entries: 2, problems: [], backup: true };
    case "hosts.save": await new Promise((r) => setTimeout(r, 300)); return /^[^#\s]+\s*$/m.test(p.text) && !p.force ? { saved: false, problems: [{ line: 3, text: "10.0.0.5", problem: "name" }] } : { saved: true, problems: [] };
    case "hosts.backup": return { text: DEMO_HOSTS };
    case "chart.boot": { const n = HW.find((x) => x.sensors.some((y) => y.id === p.id)) || HW[0], x = n.sensors.find((y) => y.id === p.id) || n.sensors[0];
      return { language: "fa", rtl: true, strings, units: { Celsius: "°C", MegaHertz: "MHz", Percent: "%", Volt: "V", Watt: "W", Rpm: "RPM", Gigabyte: "GB", Megabyte: "MB", BytesPerSecond: "B/s", None: "" },
        sensor: { ...x, node: n.name, part: n.kind } }; }
    case "shop.product": await new Promise((r) => setTimeout(r, 700));
      return { id: 1, title: "نمونهٔ محصول فروشگاه (دادهٔ نمایشی)", summary: "در برنامه، یک محصول تصادفی از سایت dfmrendering.com اینجا نمایش داده می‌شود: نام، خلاصهٔ توضیحات به‌صورت متن ساده و تصویر محصول.", link: "https://www.dfmrendering.com/shop/", image: null };
    case "history.get": { const h = hist.get(p.id) || []; const now = Math.round((Date.now() - T0) / 1000) + 600; return { sec: h.map((x) => x[0]), val: h.map((x) => x[1]), now }; }
    case "ai.state": return demoAi();
    case "ai.exec": return null;
    case "apps.state": return demoApps();
    case "dns.bench": await new Promise((r) => setTimeout(r, 1500)); return { best: "electro", inUse: ["auto"], scores: [["electro", "78.157.42.100", 12, 12, 21.4], ["shecan", "178.22.122.100", 12, 12, 28.9], ["current", "192.168.1.1", 12, 12, 31.2], ["403", "10.202.10.202", 12, 12, 44.0], ["cloudflare", "1.1.1.1", 12, 12, 96.5], ["google", "8.8.8.8", 11, 12, 102.3], ["quad9", "9.9.9.9", 0, 12, null]].map(([provider, server, answered, asked, ms]) => ({ provider, server, answered, asked, ms, reliable: answered === asked })) };
    case "assistant.state": return { status: "Available", model: { id: "qwen3-14b", name: "Qwen3 14B", size: "8.4 GB", downloaded: true }, choices: [{ id: "qwen3-14b", name: "Qwen3 14B", size: "8.4 GB", fit: "Gpu" }, { id: "qwen3-4b", name: "Qwen3 4B", size: "2.3 GB", fit: "Gpu" }], runtimeReady: true, server: "ready", busy: false, error: null, blocked: false, activity: null, chat: "2",
      // A made-up chat, for the design only: a run's outcomes are drawn from the tool's result, as in the app.
      confirm: { kind: "tests", items: [{ name: "الگوی حافظه", duration: "120" }, { name: "ماتریس CPU", duration: "60" }] },
      history: [{ id: "2", title: "رم سیستم رو چک کن", updated: Date.now() - 6e4, count: 4 }, { id: "1", title: "گرافیک رو تست کن", updated: Date.now() - 864e5, count: 2 }],
      messages: [{ role: "user", text: "رم سیستم رو چک کن", tools: [] },
        { role: "assistant", text: "تست حافظه اجرا شد و نتیجهٔ آن «موفق» بود.", tools: [{ name: "run_tests", ok: true, result: JSON.stringify({ started: true, results: [{ id: "memory.pattern", name: "الگوی حافظه", outcome: "Passed" }] }) }] },
        { role: "user", text: "صفحهٔ اورلی رو باز کن", tools: [] }, { role: "assistant", text: "صفحهٔ اورلی باز شد.", tools: [{ name: "open_page", ok: true, result: null }] }] };
    case "assistant.exec": return null;
    case "specs.get": await new Promise((r) => setTimeout(r, 300)); return { errors: [], cards: p.kind === "Storage" ? demoDrives() : DEMO_SPECS[p.kind || "Cpu"] || DEMO_SPECS.Cpu };
    case "inventory.get": return { sections: sections(), components: { Cpu: sections().slice(0, 1), Gpu: sections().slice(1, 2), Storage: sections().slice(3, 4), Network: [] },
      cpu: "AMD Ryzen 9 3950X", gpus: ["NVIDIA GeForce RTX 3090"], board: "ASUSTeK COMPUTER INC. ROG STRIX X570-E GAMING", bios: "4602", os: "Microsoft Windows 11 Pro", errors: [] };
    case "tweaks.state": return tweaks();
    case "dns.state": return tweaks().dns;
    case "site.pair": return { hasKey: false, busy: false, error: null, api: "www.dfmrendering.com", pairCode: p.cmd === "cancel" ? null : "4F9A2C", status: null, unsent: 3, shareLink: null };
    case "site.share": await new Promise((r) => setTimeout(r, 600)); return { ok: true, link: "https://www.dfmrendering.com/?mazesta_share=0123456789abcdef01234567", rows: 9 };
    case "crashes.test": return true;
    case "clean.scan": return { temp: "C:\\Users\\user\\AppData\\Local\\Temp\\", servicing: false, items: [{ id: "usertemp", bytes: 1530000000 }, { id: "wintemp", bytes: 210000000 }, { id: "wer", bytes: 5400000 }, { id: "shader", bytes: 88000000 }, { id: "delivery", bytes: null }, { id: "components", bytes: null }, { id: "recycle", bytes: 0 }] };
    case "clean.run": await new Promise((r) => setTimeout(r, 700)); return { results: p.ids.map((id) => ({ id, bytes: id === "delivery" || id === "components" ? null : 120000000, deleted: 340, kept: 12, error: null })) };
    case "clean.updates": await new Promise((r) => setTimeout(r, 900)); return { done: true, steps: [{ id: "stop", name: "wuauserv", error: null }, { id: "rename", name: "SoftwareDistribution", error: null }, { id: "rename", name: "catroot2", error: null }, { id: "start", name: "wuauserv", error: null }] };
    case "clean.restart": return { error: null };
    case "crashes.read": await new Promise((r) => setTimeout(r, 500)); return { total: 2, dumpFiles: 2, dumpsReadable: true, logReadable: true, logSince: "2026/06/12 09:10", powerLosses: 3, lastPowerLoss: "2026/09/21 22:14", powerLossTimes: [],
      crashes: [
        { at: "2026/09/30 21:42", atIsRestart: false, code: "0x00000124", tests: ["تست فشار پردازنده"], name: "WHEA_UNCORRECTABLE_ERROR", parameters: ["0x0", "0xFFFF9A0C5E2F4028", "0xBE000000", "0x800400"], parametersMean: strings.Bsod_Params_Whea, notes: [strings.Bsod_Note_Whea_Mce],
          causes: ["Cpu", "Overclock", "Heat", "Psu", "Ram", "Bios"].map((id) => ({ id, title: strings[`Bsod_Cause_${id}`], check: strings[`Bsod_Cause_${id}_Check`] })), dump: "093026-8406-01.dmp", uptimeMinutes: 47 },
        { at: "2026/08/02 10:05", atIsRestart: true, code: "0x00000116", tests: ["تست کارت گرافیک"], name: "VIDEO_TDR_FAILURE", parameters: ["0xFFFFC98F0A3D1010", "0xFFFFF8056E2A1F40", "0xFFFFFFFFC000009A", "0x4"], parametersMean: strings.Bsod_Params_Tdr, notes: [],
          causes: ["GpuDriver", "Gpu", "Heat", "Psu"].map((id) => ({ id, title: strings[`Bsod_Cause_${id}`], check: strings[`Bsod_Cause_${id}_Check`] })), dump: null, uptimeMinutes: null }] };
    case "battery.read": return [demoBattery];
    case "usb.read": return [];
    case "wallpaper.state": case "wallpaper.set": case "wallpaper.use": case "wallpaper.next": return { running: true, conflict: null, error: null, screens: [{ monitor: "1", source: "a.mp4", paused: null, error: null }],
      settings: { enabled: true, mode: "same", source: "a.mp4", perMonitor: {}, fit: "fill", align: "center", brightness: 100, looks: {}, soundMonitor: "", shuffle: false, volume: 0, speedPercent: 100, pauseOnMaximized: true, pauseOnBattery: true, paused: false, rotateMinutes: 0 },
      monitors: [{ id: "1", x: 0, y: 0, width: 2560, height: 1440, primary: true }, { id: "2", x: 2560, y: 200, width: 1920, height: 1080, primary: false }], library: [{ path: "a.mp4", name: "a.mp4", kind: "video", exists: true, thumb: null }] };
    case "camera.read": return { real: 1, names: [], virt: [] };
    case "battery.test": return p.cmd === "stop" ? null : { state: "running", minutes: p.cmd === "start" ? 0 : 12.5, battery: demoBattery, drain: p.cmd === "start" ? null : { usedMwh: 3050, meanWatts: 14.6, fullChargeMinutes: 187 } };
    case "netfix.auto": {
      const checks = ["adapter", "gateway", "internet", "dns", "web", "secure", "proxy"].map((id) => ({ id, result: "Ok", detail: "" }));
      emit("netfix", { running: "proxy" }); emit("netfix", { id: "proxy", detail: "server 127.0.0.1:10809, script —", error: null });
      emit("netfix", { id: "flush", detail: null, error: null }); await new Promise((r) => setTimeout(r, 700));
      return { verdict: "Connected", restart: false, checks, browsers: [{ id: "chrome", name: "Google Chrome", installed: true, problems: [] }, { id: "edge", name: "Microsoft Edge", installed: true, problems: [{ kind: "extension", detail: "Proxy Helper", fixable: false }] }, { id: "firefox", name: "Mozilla Firefox", installed: false, problems: [] }, { id: "opera", name: "Opera", installed: false, problems: [] }] };
    }
    case "netfix.check": await new Promise((r) => setTimeout(r, 900)); return { verdict: "DnsFails", suggested: ["proxy", "dns", "flush"], proxy: { set: true, enabled: true, server: "127.0.0.1:10809", script: null },
      checks: [{ id: "adapter", result: "Ok", detail: "Wi-Fi: 192.168.1.34" }, { id: "gateway", result: "Ok", detail: "192.168.1.1: 2 ms" }, { id: "internet", result: "Ok", detail: "8.8.8.8: echo 41 ms; 1.1.1.1: TCP 53 open" },
        { id: "dns", result: "Failed", detail: "www.msftconnecttest.com, www.google.com: not resolved (DNS 10.202.10.202)" }, { id: "web", result: "Skipped", detail: null }, { id: "proxy", result: "Skipped", detail: "on; server 127.0.0.1:10809" }] };
    case "netfix.run": await new Promise((r) => setTimeout(r, 700)); return { restart: p.steps.includes("reset"), results: p.steps.map((id) => ({ id, error: null, done: strings[{ proxy: "NetFix_Proxy_Empty", dns: p.dns === "google" ? "NetFix_Dns_Google_Done" : "NetFix_Dns_Auto_Done", flush: "NetFix_Flush_Done", reset: "NetFix_Reset_Done" }[id]] })) };
    case "site.state": case "site.check": return demoSite;
    case "site.key": demoSite = { ...demoSite, hasKey: !!p.value, status: { ...demoSite.status, key: p.value ? "ok" : "missing" } }; return demoSite;
    case "site.report": return demoSite.hasKey ? { ok: true, url: "https://www.dfmrendering.com/wp-admin/admin-post.php?action=mzc_report&id=12", link: null, updated: false } : { error: strings.Site_Err_NoKey };
    case "site.runs": return { ok: true, added: 7, known: 21, rejected: 0, pending: false, nothing: false };
    case "site.open": return null;
    case "gameboost.state": return demoGame();
    case "gameboost.tick": { const s = GAME.find((x) => x.name === p.name); if (s) s.chosen = p.on; return null; }
    case "gameboost.switch": gameOn = p.on; return { ...demoGame(), results: GAME.filter((x) => x.chosen && x.present).map((x) => ({ name: x.name, changed: x.name !== "DoSvc", error: x.name === "DoSvc" ? "Access is denied" : null })) };
    case "tweaks.pref": tweakState.set(p.id, p.on ? "Applied" : "NotApplied"); return { error: null, state: tweakState.get(p.id) };
    case "tweaks.run": await new Promise((r) => setTimeout(r, 900));
      return { results: p.ids.map((id) => { const x = TWEAKS.find((y) => y[0] === id); if (!x[3]) tweakState.set(id, p.undo ? "NotApplied" : "Applied");
        return { id, name: strings[`Tweak_${x[2]}`], error: id === "teredo" ? "netsh.exe interface teredo set state disabled: exit code 1" : null, done: id === "tempFiles" ? strings.Tweak_TempFiles_Done.replace("{0}", "1284").replace("{1}", "912").replace("{2}", "37") : null, state: x[3] ? "Unknown" : tweakState.get(id) }; }) };
    case "tweaks.update": await new Promise((r) => setTimeout(r, 600)); demoUpdate = p.profile; if (p.profile !== "Recommended") demoPause = null; return { error: null, update: demoUpdate, pausedUntil: demoPause };
    case "tweaks.pause": await new Promise((r) => setTimeout(r, 400)); demoPause = p.until || null; if (demoPause && demoUpdate === "Disabled") demoUpdate = "Default"; return { error: null, update: demoUpdate, pausedUntil: demoPause };
    case "tweaks.dns": await new Promise((r) => setTimeout(r, 600)); { const d = tweaks().dns; d.adapters[0].provider = p.provider; d.adapters[0].servers = p.provider === "auto" ? ["192.168.1.1"] : d.providers.find((x) => x.id === p.provider).servers; return { error: null, dns: d }; }
    case "tests.state": return tests();
    case "tests.log": return DEMO_LOG;
    case "bench.state": return bench();
    case "bench.peers": return demoPeers(true);
    case "bench.history": return [["1405/07/07 12:24", "DESKTOP-CBSHJEH", "Intel Core i9-13900K", "1012 GFLOPS", true], ["1405/07/07 12:42", "ALI", "AMD Ryzen 9 3950X", "412 GFLOPS", false]].map(([at, machine, part, value, hybrid], k) => ({ id: `r${k}`, at, machine, part, value, app: "0.7.1", featured: k === 0, note: k === 0 ? "خنک‌کننده آبی ۳۶۰" : null, detail: demoDetail(value, hybrid, at.slice(0, 10), hybrid) }));
    case "bench.detail": return { mine: demoDetail("412 GFLOPS", false, "2026/09/29", false), theirs: demoDetail("861 GFLOPS", !!p.oc, "2026/09/20", true), median: "905 GFLOPS", references: p.part === "AMD Ryzen 9 7950X" ? 2 : 0,
      members: [["921 GFLOPS", "2026/09/21"], ["905 GFLOPS", "2026/09/12"], ["880 GFLOPS", "2026/08/30"]].map(([value, at]) => ({ value, at, gap: demoGap(412, parseFloat(value)) })) };
    case "bench.mark": case "bench.oc": case "bench.alias": return null;
    case "checkup.state": return { running: false, own: false, minutes: 8, plan: [strings.Test_Cpu_Stress, strings.Test_Cpu_SingleCore, strings.Test_Memory_Pattern, strings.Test_Gpu_Steady, strings.Test_Storage_Smart],
      tests: [{ id: "cpu.stress", name: strings.Test_Cpu_Stress, at: "14:20", outcome: "Passed", outcomeText: strings.Test_Outcome_Passed, findings: DEMO_FINDINGS.cpu() },
        { id: "memory.pattern", name: strings.Test_Memory_Pattern, at: "14:23", outcome: "Passed", outcomeText: strings.Test_Outcome_Passed, findings: [] },
        { id: "gpu.steady", name: strings.Test_Gpu_Steady, at: "14:25", outcome: "Failed", outcomeText: strings.Test_Outcome_Failed, findings: DEMO_FINDINGS.gpu() }],
      runs: [{ id: "bench.cpu.multi", name: strings.Bench_Cpu_Multi, at: "14:32", findings: DEMO_FINDINGS.cpu() }] };
    case "checkup.setup": await new Promise((r) => setTimeout(r, 400)); return DEMO_FINDINGS.setup();
    case "checkup.run": return false;
    case "app.quiet": return false;
    case "access.state": return { enforce: false, login: false, plan: "free", locks: [], message: "", signedIn: false, account: null };
    case "messages.state": case "messages.read": return { unread: msgs.filter((m) => !m.read).length, items: msgs };
    case "messages.open": return null;
    case "upd.state": case "upd.check": return { current: "0.10.0", state: "Available", progress: 0, error: null, checkedAt: "2026/09/29 14:10", site: "https://www.dfmrendering.com/mazesta/", canInstall: new URLSearchParams(location.search).has("client"),
      latest: { version: "0.10.1", size: 134217728, date: "2026/10/06", notes: "+ به‌روزرسانی با یک کلیک، همراه با فهرست تغییرات\n+ نور RGB بی‌پنجره، ذخیره‌شده و قابل کنترل از Tray\n+ پروفایل فن برای همه‌ی فن‌ها\n~ «نمایش نمودارها»: چیدمان فشرده و عنوان‌های انگلیسی\n~ پمپ AIO هرگز زیر ۶۰٪ نمی‌رود\n! رفع گیر کردن صفحه‌ی RGB روی «در حال اتصال»\n! رفع نوشته‌ی ناخوانا کنار منوی کناری" },
      data: { lists: 9, downloaded: 2, published: "2026/09/29 13:50", syncedAt: "2026/09/29 14:10" } };
    case "upd.now": return { ...(await call("upd.state", {}, emit)), state: "Installing" };
    case "autorun.state": case "autorun.services": case "autorun.undo": case "autorun.startup": return { services: [{ name: "AcmeUpdater", display: "Acme Updater", note: "Keeps Acme apps up to date", path: "C:\\Program Files\\Acme\\updater.exe", running: true }, { name: "PrintHelper", display: "Print Helper", note: null, path: "C:\\Program Files\\Printer\\help.exe", running: false }], startup: [{ id: "hkcu|Discord", name: "Discord", command: "C:\\Users\\me\\AppData\\Local\\Discord\\Update.exe --processStart Discord.exe", source: "hkcu", enabled: true }, { id: "hklm|Steam", name: "Steam", command: "\"C:\\Program Files (x86)\\Steam\\steam.exe\" -silent", source: "hklm", enabled: false }], held: [], errors: [] };
    case "rgb.state": return rgbState();
    case "rgb.look": return { connected: rgbOn, waiting: false, devices: rgbState().devices };
    case "rgb.start": rgbOn = true; rgbMakers = p?.keepMakers ? [] : ["ASUS Armoury Crate / Aura", "Corsair iCUE"]; return rgbState();
    case "rgb.release": rgbOn = false; rgbMakers = []; return rgbState();
    case "rgb.set": rgbReport = true; { const cs = PALETTES.find((x) => x.id === p.palette)?.colors || (p.palette ? p.palette.slice(7).split(",") : p.color ? [p.color] : null);
      const shown = { fx: cs || p.modeName ? p.modeName || "Static" : "Static", colors: cs || [p.modeName ? "#ffffff" : "#000000"], speed: p.speed ?? 50, bright: p.brightness ?? 100, back: p.direction === "rtl" || p.direction === "btt" };
      if (p.device < 0) rgbLooks.clear(); rgbLooks.set(p.device, shown); } return rgbState();
    case "rgb.zone": case "rgb.identify": case "rgb.probe": case "rgb.led": return rgbState();
    case "shield.firewall": return { ok: true, profiles: [{ name: "Domain", on: true }, { name: "Private", on: true }, { name: "Public", on: shieldState.fwOn }],
      blocked: [{ path: "C:\\Games\\Foo\\foo.exe", name: "foo.exe", inbound: true, outbound: true }, { path: "D:\\Tools\\updater.exe", name: "updater.exe", inbound: false, outbound: true }, { path: "C:/Program Files/Vendor/agent.exe", name: "agent.exe", inbound: false, outbound: true, ours: false }].map((b) => ({ ours: true, ...b })) };
    case "shield.av": return { ok: true, defender: true, realTime: !shieldState.avStopped, stopped: shieldState.avStopped, restore: true, policy: false, tamper: true, other: null, products: [{ name: "Windows Defender", on: true }],
      exclusions: [{ path: "D:\\Renders", folder: true, exists: true }, { path: "C:\\Tools\\keygen-test.exe", folder: false, exists: true }, { path: "E:\\Old", folder: true, exists: false }] };
    case "shield.processes": return [["Chrome", "C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe", 14], ["Steam", "C:\\Program Files (x86)\\Steam\\steam.exe", 1], ["Discord", "C:\\Users\\Saeed\\AppData\\Local\\Discord\\app-1.0.9\\Discord.exe", 5],
      ["Blender", "C:\\Program Files\\Blender Foundation\\Blender 5.2\\blender.exe", 1], ["foo", "C:\\Games\\Foo\\foo.exe", 1]].map(([name, path, count]) => ({ name: name + ".exe", path, count }));
    case "shield.menu": return { firewall: shieldMenu.firewall, antivirus: shieldMenu.antivirus };
    case "shield.menuSet": shieldMenu[p.kind === "firewall" ? "firewall" : "antivirus"] = !!p.on; return { ...shieldMenu };
    case "shield.pick": return { path: p.kind === "folder" ? "D:\\Projects\\Renders" : "C:\\Games\\Demo\\demo.exe" };
    case "shield.fwSwitch": shieldState.fwOn = !!p.on; return { ok: true };
    case "shield.avStop": return p.permanent ? { ok: false, security: true, error: "Tamper Protection" } : (shieldState.avStopped = true, { ok: true });
    case "shield.avStart": shieldState.avStopped = false; return { ok: true };
    case "shield.openSecurity": return { ok: true };
    case "shield.block": case "shield.unblock": case "shield.exclude": case "shield.unexclude": return { ok: true };
    case "cooler.state": if (/[?&]nocooler/.test(location.search)) return { found: false, name: "DeepCool MYSTIQUE", width: 480, height: 640, maxFrames: 60, picture: true };
      if (/[?&]ryujin/.test(location.search)) return { found: true, busy: false, name: "ASUS ROG Ryujin III", width: 320, height: 240, maxFrames: 60, maker: "asus", picture: !/ryujin=none/.test(location.search), ownPlace: true, light: true };
      return { maker: "deepcool", picture: true, ownPlace: false, light: false, found: true, busy: false, name: "DeepCool MYSTIQUE", width: 480, height: 640, maxFrames: 60 };
    case "cooler.pick": return null;   // no dialog in the browser preview
    case "cooler.upload": case "cooler.clear": await new Promise((r) => setTimeout(r, 1500)); return { done: true, erased: true, error: null, maker: "back", seconds: 1.5 };
    case "cooler.light": return { percent: p?.percent ?? 80, error: null };
    case "cooler.test": await new Promise((r) => setTimeout(r, 1500)); return { turns: [90, 180, 270, 0].map((degrees) => ({ degrees, confirmed: true })), light: true, restored: true, error: null, maker: "back" };
    case "fans.state": return fansState();
    case "fans.set": fanSet[p.id] = { ...(fanSet[p.id] || { manual: 50, source: "cpu", points: [[30, 30], [50, 40], [65, 60], [75, 80], [85, 100]] }), mode: p.mode, ...(p.percent != null ? { manual: p.percent } : {}), ...(p.source ? { source: p.source } : {}), ...(p.points ? { points: p.points } : {}) }; return fansState();
    case "fans.reset": fanSet = {}; fanProfile = "auto"; return fansState();
    case "fans.profile": fanProfile = p.name; return fansState();
    case "fans.profile.save": fanCustom.push(p.name); fanProfile = p.name; return fansState();
    case "fans.profile.delete": fanCustom.splice(fanCustom.indexOf(p.name), 1); fanProfile = "custom"; return fansState();
    case "fans.label": return fansState();
    case "fans.identify": await new Promise((r) => setTimeout(r, 1200)); return { id: p.id, answer: "fan", start: 700, peak: 1500, duty: 40, suggest: null };
    case "gpufan.state": return gpuFanState();
    case "gpufan.set": gpuFan = { ...gpuFan, mode: p.mode, ...(p.source ? { source: p.source } : {}), ...(p.points ? { points: p.points } : {}) }; gpuFanProfile = "custom"; return gpuFanState();
    case "gpufan.reset": gpuFan = { ...gpuFan, mode: "auto" }; gpuFanProfile = "auto"; return gpuFanState();
    case "gpufan.profile": gpuFanProfile = p.name; gpuFan = { ...gpuFan, mode: p.name === "auto" ? "auto" : "curve", ...(gpuFanPresets[p.name] ? { points: gpuFanPresets[p.name] } : {}) }; return gpuFanState();
    case "gpufan.profile.save": gpuFanCustom.push(p.name); gpuFanProfile = p.name; return gpuFanState();
    case "gpufan.profile.delete": gpuFanCustom.splice(gpuFanCustom.indexOf(p.name), 1); gpuFanProfile = "custom"; return gpuFanState();
    case "tuning.state": return tuning();
    case "tuning.set": if (p.field === "curve") { form.core = p.core; form.coreValue = +p.core; form.capValue = +p.cap; form.maxClock = p.cap; } return null;
    case "reports.state": return reports();
    case "reports.sessionSummary": return true;
    case "drives.ioFaults": return demoIo.slice();
    case "drives.cableFixed": demoIo.length = 0; return null;
    case "bitlocker.get": return { known: true, volumes: [{ letter: "C:", state: "WaitingForActivation", canLock: true, recovery: false }, { letter: "D:", state: "Off", canLock: false, recovery: null }] };
    case "tools.state": return { busy: false, status: strings.Tools_Result_Healthy, percent: 100, canCancel: false,
      output: ["Beginning system scan.  This process will take some time.", "", "Beginning verification phase of system scan.", "Verification 100% complete.", "", "Windows Resource Protection did not find any integrity violations."],
      pageFile: [{ label: strings.Tools_PageFile_Managed, value: "C:\\pagefile.sys" }, { label: strings.Tools_PageFile_Size, value: "16384 MB" }, { label: strings.Tools_PageFile_Used, value: "120 MB" }] };
    case "gaming.state": return { status: "", gameMode: strings.Gaming_On, gpuScheduling: strings.Gaming_On, plans: [{ index: 0, name: "Balanced", active: false }, { index: 1, name: "High performance", active: false }, { index: 2, name: "AMD Ryzen™ High Performance", active: true }] };
    case "settings.state": return { language: "fa", languages: ["en", "fa"], renderMode: "software", renderModes: ["auto", "software"], interval: "2", storageInterval: "900", displayName: "", message: "",
      trayFirst: "20", trayIdle: "10", trayWatch: "30", trayHealth: "30", trayCpuAlert: "95", trayGpuAlert: "95", trayStatus: "Tray: اجرا نمی‌شود · اجرا با ورود به ویندوز: خیر", canEnableTray: true, canDisableTray: false, dataFolder: "D:\\Mazesta-Test\\Data", mode: strings.Settings_Mode_Portable, version: "demo",
      overlayVisible: false, overlayCorner: "TopLeft", overlayCorners: ["TopLeft", "TopRight", "BottomLeft", "BottomRight"].map((c) => ({ value: c, label: strings[`Overlay_Corner_${c}`] })), hotkey: "Ctrl+Shift+O" };
    default: return null;
  }
}

// The storage page's drive cards in the preview, with each drive's own report on them: a healthy NVMe drive that runs warm, and a failing hard disk.
function demoDrives() {
  const s = (k, ...a) => a.reduce((x, v, i) => x.replace(`{${i}}`, v), strings[k] || k), r = (k, value, more = false, extra = {}) => ({ label: strings[k] || k, value, more, ...extra });
  return [
    { title: s("SystemInfo_StorageN", "1"), rows: [r("SystemInfo_Name", "Samsung SSD 980 PRO 1TB (C:)"), r("SystemInfo_MediaType", "SSD"), r("SystemInfo_BusType", "NVMe"), r("SystemInfo_Size", "1000 GB"),
      r("SystemInfo_Health", "سالم (97%)", false, { level: "Good", bar: 0.97 }), r("Spec_Temperature", "63 °C (max 74 °C)", false, { level: "Watch", why: strings.DriveWhy_Temp }),
      r("Spec_NvmeWarning", "ندارد"), r("Spec_NvmeMediaErrors", "0"), r("Spec_NvmeUnsafeShutdowns", "87", true), r("DriveNvme_HostReads", "416,096,773", true), r("DriveNvme_WarnThreshold", "82 °C", true)],
      alerts: [{ text: s("DriveIssue_Warm", "63"), level: "Watch" }] },
    { title: s("SystemInfo_StorageN", "2"), rows: [r("SystemInfo_Name", "WDC WD20PURZ-85GU6Y0 (D:)"), r("SystemInfo_MediaType", "HDD"), r("SystemInfo_BusType", "SATA"), r("SystemInfo_Size", "2000 GB"),
      r("SystemInfo_Health", "معیوب (6%)", false, { level: "Fail", bar: 0.06 }), r("Spec_Temperature", "41 °C"),
      r("05 · " + strings.DriveAttr_5, "976 (1 / 1 / 140)", false, { level: "Fail", why: strings.DriveWhy_AtaThreshold }), r("C5 · " + strings.DriveAttr_197, "14 (200 / 200 / 0)", false, { level: "Watch", why: strings.DriveWhy_Sectors }),
      r("09 · " + strings.DriveAttr_9, "28775 (61 / 61 / 0)", true), r("C2 · " + strings.DriveAttr_194, "41 °C (106 / 99 / 0)", true)],
      alerts: [{ text: s("DriveIssue_AttrFailing", strings.DriveAttr_5, "05"), level: "Fail" }, { text: s("DriveIssue_Worn", "6"), level: "Fail" }, { text: s("DriveIssue_BadSectors", "976"), level: "Watch" }, { text: strings.Spec_DriveBackup, level: "Fail" }] },
  ];
}
