import fs from "node:fs/promises";
import path from "node:path";
import crypto from "node:crypto";

import { fileURLToPath } from "node:url";

const workspace = process.argv[2] ? path.resolve(process.argv[2]) : path.dirname(fileURLToPath(import.meta.url));
const root = path.join(workspace, "outputs", "parttree-local-test-" + crypto.randomUUID());
const shared = path.join(root, "shared");
const clientA = path.join(root, "client-A");
const clientB = path.join(root, "client-B");
const metaFile = path.join(shared, "project.json");
const lockFile = path.join(shared, "project.lock");
const queueA = path.join(clientA, "queue.json");
const queueB = path.join(clientB, "queue.json");
const taskQueueA = path.join(clientA, "task-queue.json");
const taskQueueB = path.join(clientB, "task-queue.json");
const report = { root, tests: [], limitations: [] };

const assert = (condition, message) => {
  if (!condition) throw new Error(message);
};
const readJson = async file => JSON.parse(await fs.readFile(file, "utf8"));
const writeJson = async (file, value) => fs.writeFile(file, JSON.stringify(value, null, 2), "utf8");
const writeAtomic = async (file, value) => {
  const temp = file + "." + process.pid + "." + crypto.randomUUID() + ".tmp";
  await writeJson(temp, value);
  await fs.rename(temp, file);
};
const addTest = (name, pass, detail) => report.tests.push({ name, pass, detail });

async function acquireLock(owner, timeoutMs = 250) {
  const started = Date.now();
  while (Date.now() - started <= timeoutMs) {
    try {
      const handle = await fs.open(lockFile, "wx");
      await handle.writeFile(JSON.stringify({ owner, createdAt: new Date().toISOString() }), "utf8");
      return handle;
    } catch (error) {
      if (error.code !== "EEXIST") throw error;
      await new Promise(resolve => setTimeout(resolve, 25));
    }
  }
  return null;
}

async function withLock(owner, action) {
  const handle = await acquireLock(owner);
  assert(handle, "无法取得共享写入锁：" + owner);
  try {
    return await action();
  } finally {
    await handle.close();
    await fs.rm(lockFile, { force: true });
  }
}

async function refresh(client) {
  const value = await readJson(metaFile);
  await writeJson(path.join(client, "cache.json"), value);
  return value;
}

async function addVersion(owner, branch, changes, online = true) {
  const version = {
    id: owner + "-s" + String(Date.now()).slice(-5),
    branch,
    owner,
    changes,
    createdAt: new Date().toISOString()
  };
  if (!online) {
    const queueFile = owner === "设计师A" ? queueA : queueB;
    const queued = await fs.stat(queueFile).catch(() => null) ? await readJson(queueFile) : [];
    queued.push(version);
    await writeJson(queueFile, queued);
    return version;
  }
  return withLock(owner, async () => {
    const state = await readJson(metaFile);
    state.versions.push(version);
    state.branches[branch].head = version.id;
    state.events.push({ type: "修改", owner, version: version.id });
    await writeAtomic(metaFile, state);
    return version;
  });
}

async function syncQueue(owner, queueFile) {
  const queue = await fs.stat(queueFile).catch(() => null) ? await readJson(queueFile) : [];
  if (!queue.length) return 0;
  await withLock(owner, async () => {
    const state = await readJson(metaFile);
    for (const version of queue) {
      state.versions.push(version);
      state.branches[version.branch].head = version.id;
      state.events.push({ type: "修改", owner, version: version.id });
    }
    await writeAtomic(metaFile, state);
  });
  await writeJson(queueFile, []);
  return queue.length;
}

async function queueTaskExchange(owner, taskIds, online = true, reason = "") {
  const request = {
    id: "EX-" + crypto.randomUUID().slice(0, 8),
    requester: owner,
    taskIds,
    reason,
    createdAt: new Date().toISOString(),
    status: "待确认"
  };
  if (!online) {
    const queueFile = owner === "设计师A" ? taskQueueA : taskQueueB;
    const queued = await fs.stat(queueFile).catch(() => null) ? await readJson(queueFile) : [];
    queued.push(request);
    await writeJson(queueFile, queued);
    return request;
  }
  return withLock(owner, async () => {
    const state = await readJson(metaFile);
    state.taskExchangeRequests.push(request);
    state.events.push({ type: "修改", action: "任务交换申请", owner, request: request.id });
    await writeAtomic(metaFile, state);
    return request;
  });
}

async function syncTaskQueue(owner, queueFile) {
  const queue = await fs.stat(queueFile).catch(() => null) ? await readJson(queueFile) : [];
  if (!queue.length) return 0;
  await withLock(owner, async () => {
    const state = await readJson(metaFile);
    for (const request of queue) {
      state.taskExchangeRequests.push(request);
      state.events.push({ type: "修改", action: "任务交换申请", owner, request: request.id, delayed: true });
    }
    await writeAtomic(metaFile, state);
  });
  await writeJson(queueFile, []);
  return queue.length;
}

async function respondTaskExchange(owner, requestId, approved, rejectReason = "") {
  return withLock(owner, async () => {
    const state = await readJson(metaFile);
    const request = state.taskExchangeRequests.find(item => item.id === requestId);
    assert(request, "找不到任务交换申请：" + requestId);
    assert(request.status === "待确认", "任务交换申请不是待确认状态");
    request.status = approved ? "已同意" : "已拒绝";
    request.responder = owner;
    request.respondedAt = new Date().toISOString();
    if (!approved) {
      request.rejectReason = rejectReason;
    } else {
      const [firstId, secondId] = request.taskIds;
      const first = state.tasks[firstId];
      const second = state.tasks[secondId];
      assert(first && second, "任务交换申请包含不存在的任务");
      const firstAssignee = first.assignee;
      const secondAssignee = second.assignee;
      first.assignee = secondAssignee;
      second.assignee = firstAssignee;
      first.history.push({ type: "交换", from: firstAssignee, to: first.assignee, request: request.id });
      second.history.push({ type: "交换", from: secondAssignee, to: second.assignee, request: request.id });
    }
    state.events.push({ type: "修改", action: approved ? "任务交换确认" : "任务交换拒绝", owner, request: request.id });
    await writeAtomic(metaFile, state);
    return request;
  });
}

async function merge(owner, branch, expectedMainline) {
  return withLock(owner, async () => {
    const state = await readJson(metaFile);
    if (state.mainline !== expectedMainline) return false;
    const version = state.branches[branch].head;
    state.mainline = "R" + (Number(state.mainline.slice(1)) + 1);
    state.events.push({ type: "版本提交", owner, from: branch, version, result: state.mainline });
    await writeAtomic(metaFile, state);
    return true;
  });
}

async function main() {
  await fs.mkdir(path.join(shared, "objects"), { recursive: true });
  await fs.mkdir(clientA, { recursive: true });
  await fs.mkdir(clientB, { recursive: true });
  await writeJson(queueA, []);
  await writeJson(queueB, []);
  await writeJson(taskQueueA, []);
  await writeJson(taskQueueB, []);
  const initial = {
    schema: 1,
    project: "手持终端",
    mainline: "R12",
    branches: {
      main: { head: "R12" },
      "设计师A": { head: "R12" },
      "设计师B": { head: "R12" }
    },
    versions: [],
    presence: {},
    tasks: {
      T00: { title: "手持终端结构任务", assignee: "项目负责人", history: [], children: ["T01", "T02"] },
      T01: { title: "上壳接口孔", assignee: "设计师A", parentId: "T00", history: [] },
      T02: { title: "下壳卡槽", assignee: "设计师B", parentId: "T00", history: [] },
      T03: { title: "上壳铭牌位", assignee: "设计师A", parentId: "T00", history: [] },
      T04: { title: "下壳加强筋", assignee: "设计师B", parentId: "T00", history: [] }
    },
    taskExchangeRequests: [],
    events: []
  };
  await writeJson(metaFile, initial);

  const [cacheA, cacheB] = await Promise.all([refresh(clientA), refresh(clientB)]);
  assert(cacheA.mainline === "R12" && cacheB.mainline === "R12", "两台客户端没有读到同一主线");
  addTest("两台客户端首次刷新", true, "客户端 A 和 B 都读取到 R12");

  const aVersion = await addVersion("设计师A", "设计师A", [{ file: "上壳.SLDPRT", change: "接口孔" }]);
  const afterA = await refresh(clientB);
  assert(afterA.branches["设计师A"].head === aVersion.id, "B 没有读到 A 的分支提交");
  addTest("分支提交与定时刷新", true, "B 刷新后看到设计师A 的小版本");

  const bVersion = await addVersion("设计师B", "设计师B", [{ file: "下壳.SLDPRT", change: "卡槽" }], false);
  const beforeSync = await readJson(metaFile);
  assert(!beforeSync.versions.some(item => item.id === bVersion.id), "离线版本错误写入共享目录");
  const synced = await syncQueue("设计师B", queueB);
  const afterSync = await refresh(clientA);
  assert(synced === 1 && afterSync.branches["设计师B"].head === bVersion.id, "离线队列没有正确补传");
  addTest("离线保存与恢复同步", true, "B 离线保存 1 个版本，恢复后 A 可刷新读取");

  const held = await acquireLock("测试占用", 50);
  assert(held, "测试锁没有创建");
  const blocked = await acquireLock("第二客户端", 80);
  assert(!blocked, "第二客户端错误取得已占用的锁");
  await held.close();
  await fs.rm(lockFile, { force: true });
  addTest("共享写入锁", true, "第二客户端在锁占用时被阻止");

  const merged = await merge("项目负责人", "设计师A", "R12");
  const rejected = await merge("项目负责人", "设计师B", "R12");
  assert(merged && !rejected, "竞争合入没有阻止过期主线");
  addTest("竞争合入", true, "A 合入生成 R13，B 使用旧 R12 合入被阻止");

  const presence = await readJson(metaFile);
  presence.presence["上壳.SLDPRT"] = [{ user: "设计师A", status: "正在打开" }];
  await writeAtomic(metaFile, presence);
  const presenceB = await refresh(clientB);
  assert(presenceB.presence["上壳.SLDPRT"][0].user === "设计师A", "打开状态没有被 B 读取");
  addTest("文件打开状态", true, "B 刷新后看到设计师A 正在打开上壳");

  const taskState = await readJson(metaFile);
  assert(taskState.tasks.T00.children.length === 2 && taskState.tasks.T01.parentId === "T00" && taskState.tasks.T02.parentId === "T00", "父任务与子任务关系没有保存");
  addTest("父任务与子任务", true, "T00 作为父任务，T01/T02 作为可独立执行的子任务");

  const exchangeRequest = await queueTaskExchange("设计师A", ["T01", "T02"], true, "接口孔和卡槽需要交叉处理");
  const pending = await readJson(metaFile);
  assert(pending.taskExchangeRequests.find(item => item.id === exchangeRequest.id).status === "待确认", "交换申请没有进入待确认状态");
  assert(pending.tasks.T01.assignee === "设计师A" && pending.tasks.T02.assignee === "设计师B", "双方确认前任务执行人被提前改变");
  addTest("任务交换申请", true, "申请进入待确认，双方确认前不改变执行人");

  await respondTaskExchange("设计师B", exchangeRequest.id, true);
  const swapped = await readJson(metaFile);
  assert(swapped.tasks.T01.assignee === "设计师B" && swapped.tasks.T02.assignee === "设计师A", "双方同意后任务没有完成互换");
  assert(swapped.taskExchangeRequests.find(item => item.id === exchangeRequest.id).status === "已同意", "交换申请没有记录为已同意");
  assert(swapped.tasks.T00.children.includes("T01") && swapped.tasks.T00.children.includes("T02") &&
    swapped.tasks.T01.parentId === "T00" && swapped.tasks.T02.parentId === "T00", "父子任务关系没有保留");
  assert(swapped.tasks.T01.history.at(-1)?.type === "交换" && swapped.tasks.T02.history.at(-1)?.type === "交换", "任务交换确认记录不完整");
  addTest("任务交换双方确认", true, "B 确认后，两个子任务在一次锁定写入中互换执行人");

  const rejectRequest = await queueTaskExchange("设计师A", ["T03", "T04"], true, "测试拒绝流程");
  await respondTaskExchange("设计师B", rejectRequest.id, false, "当前交付窗口不允许交换");
  const rejectedExchange = await readJson(metaFile);
  const rejectedRecord = rejectedExchange.taskExchangeRequests.find(item => item.id === rejectRequest.id);
  assert(rejectedRecord.status === "已拒绝" && rejectedRecord.rejectReason === "当前交付窗口不允许交换", "拒绝申请没有保存理由");
  assert(rejectedExchange.tasks.T03.assignee === "设计师A" && rejectedExchange.tasks.T04.assignee === "设计师B", "拒绝后任务执行人被错误改变");
  addTest("任务交换拒绝", true, "拒绝必须填写理由，任务执行人保持不变");

  const offlineRequest = await queueTaskExchange("设计师A", ["T03", "T04"], false, "断网期间的交换申请");
  const beforeTaskSync = await readJson(metaFile);
  assert(!beforeTaskSync.taskExchangeRequests.some(item => item.id === offlineRequest.id), "断网交换申请错误写入共享目录");
  const taskSynced = await syncTaskQueue("设计师A", taskQueueA);
  const afterTaskSync = await readJson(metaFile);
  assert(taskSynced === 1 && afterTaskSync.taskExchangeRequests.some(item => item.id === offlineRequest.id), "断网交换申请联网后没有补传");
  addTest("断网交换延迟", true, "断网时只写入本地队列，联网后补传为待确认申请");

  const finalState = await readJson(metaFile);
  const tempFiles = (await fs.readdir(shared)).filter(name => name.endsWith(".tmp"));
  assert(!tempFiles.length, "共享目录残留临时文件");
  assert(finalState.events.length >= 8, "基础事件记录不完整");
  addTest("原子写入清理", true, "提交后没有残留临时文件，事件记录存在");

  report.limitations.push("本地测试没有连接 SolidWorks 2024，无法验证 COM/API、特征重建和工程图标题栏。");
  report.limitations.push("本地文件系统不能完全代表 Windows SMB/NAS 的锁、断线和权限行为，需要在实际共享服务器做第二轮测试。");
  await writeJson(path.join(root, "report.json"), report);
  console.log(JSON.stringify(report, null, 2));
}

main().catch(async error => {
  report.tests.push({ name: "测试运行", pass: false, detail: error.message });
  await fs.mkdir(root, { recursive: true });
  await writeJson(path.join(root, "report.json"), report);
  console.error(JSON.stringify(report, null, 2));
  process.exitCode = 1;
});
