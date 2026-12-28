"""Standalone author editor using the existing local authoring and N01 services."""
from __future__ import annotations

import base64
from hashlib import sha256
import json
from pathlib import Path
import queue
import threading
import tkinter as tk
from tkinter import filedialog, messagebox, simpledialog, ttk

from tools.authoring.document import AuthoringError
from tools.authoring.editor_service import EditorService
from tools.authoring import editor_translation as translation


def buffer_edits(document: dict, replacement: str) -> list[dict]:
    """Map common prefix/suffix to checked byte offsets, not Tk character indices."""
    original = document["text"]
    if original == replacement:
        return []
    encoding = document["encoding"]
    boms = {"utf-8": b"\xef\xbb\xbf", "utf-16-le": b"\xff\xfe", "utf-16-be": b"\xfe\xff"}
    bom = boms.get(encoding, b"") if document["bom_length"] else b""
    try:
        source = bom + original.encode(encoding)
        if len(bom) != document["bom_length"] or sha256(source).hexdigest() != document["revision"]:
            raise AuthoringError("encoding", "原始字节不能精确重建；使用旧稿兼容路径或另存规范稿。")
        prefix = 0
        while prefix < min(len(original), len(replacement)) and original[prefix] == replacement[prefix]:
            prefix += 1
        suffix = 0
        while (suffix < min(len(original), len(replacement)) - prefix
               and original[-suffix - 1] == replacement[-suffix - 1]):
            suffix += 1
        end = len(original) - suffix
        new = replacement[prefix:len(replacement) - suffix]
        new.encode(encoding)
        return [{"start": len(bom) + len(original[:prefix].encode(encoding)),
                 "end": len(bom) + len(original[:end].encode(encoding)),
                 "expected": original[prefix:end], "replacement": new}]
    except UnicodeError as error:
        raise AuthoringError("encoding", "当前编码不能表示编辑内容；请另存 UTF-8 规范稿。") from error


def manifest_template(kind: str) -> dict:
    base = {"schema": 1, "id": "demo.notes", "name": "原创模组", "version": "1.0.0",
            "requires": {}, "conflicts": [], "load_after": []}
    types = {
        "resource.background": ("resource", "none", ["resource.background"],
                                {"target": "default", "path": "background.png"}),
        "resource.table": ("resource", "none", ["resource.table"], {"path": "notes.csv"}),
        "native_adapter": ("native_adapter", "native", ["native.option"], {"adapter": "snake.auto-sweep"}),
        "rules": ("rules", "required", ["rules.command"],
                  {"commands": [{"number": 801, "label": "Garden", "function": "MOD_GARDEN"}],
                   "events": {}, "lifecycle": {}}),
    }
    mode, binding, capabilities, entry = types[kind]
    return {**base, "kind": mode, "save_binding": binding, "capabilities": capabilities, "entry": entry}


def manifest_from_fields(fields: dict[str, str]) -> dict:
    """Form conversion only, not runtime validation."""
    structured = {"schema", "requires", "conflicts", "load_after", "capabilities", "entry"}
    try:
        return {key: json.loads(value) if key in structured else value for key, value in fields.items()}
    except ValueError as error:
        raise AuthoringError("manifest", "JSON 字段格式无效；请修改依赖、能力或入口字段。") from error


def literal_preview(text: str) -> str:
    """Visual-only preview of literal lines; deliberately not execution."""
    return "\n".join(line.strip()[2:] for line in text.splitlines() if line.strip().startswith("说 "))


class AuthorEditor:
    def __init__(self, window: tk.Tk):
        self.window = window
        self.service = None
        self.document = None
        self.source = None
        self.source_inspection = None
        self.candidate = None
        self.last_receipt = None
        self.busy = False
        self.jobs = queue.Queue()
        self.base_pack = None
        self.host_assembly = None
        self.official_root = None
        self.community_packages = []
        self.community_label = tk.StringVar(value="未选择其他社区依赖包")
        self.status = tk.StringVar(value="请新建或打开独立作者工程。")
        self.search = tk.StringVar()
        self.method_sources = tk.StringVar()
        self.mod_type = tk.StringVar(value="resource.background")
        self.rows = []
        self.diagnostics = []
        window.title("EraTW-Next 作者编辑器 · Mod / 口上")
        window.geometry("1280x820")
        window.minsize(960, 640)
        window.protocol("WM_DELETE_WINDOW", self.close)
        top = ttk.Frame(window, padding=8)
        top.pack(fill="x")
        for label, fn in (
            ("新建工程", self.new_project), ("打开工程", self.open_project), ("新建文档", self.new_document),
            ("检查", self.check_document), ("显示差异并保存", self.save), ("恢复", self.restore),
            ("导入选定文件", self.import_files), ("刷新", self.refresh), ("旧稿兼容", self.legacy)):
            ttk.Button(top, text=label, command=fn).pack(side="left", padx=2)
        ttk.Label(window, textvariable=self.status, padding=(8, 2)).pack(fill="x")

        layout = ttk.Panedwindow(window, orient="horizontal")
        layout.pack(fill="both", expand=True, padx=8, pady=4)
        left = ttk.Frame(layout, padding=4)
        center = ttk.Notebook(layout)
        right = ttk.Frame(layout, padding=4)
        layout.add(left, weight=1)
        layout.add(center, weight=4)
        layout.add(right, weight=2)
        ttk.Label(left, text="工程文档 · 搜索路径/类型").pack(anchor="w")
        ttk.Entry(left, textvariable=self.search).pack(fill="x")
        self.search.trace_add("write", lambda *_: self.filter_documents())
        self.documents = ttk.Treeview(left, columns=("kind",), show="tree headings", selectmode="browse")
        self.documents.heading("#0", text="文档")
        self.documents.heading("kind", text="类型")
        self.documents.column("#0", width=205)
        self.documents.column("kind", width=75)
        self.documents.pack(fill="both", expand=True)
        self.documents.bind("<<TreeviewSelect>>", self.select_document)

        self.editor_tab = ttk.Frame(center)
        self.mod_tab = ttk.Frame(center)
        self.source_tab = ttk.Frame(center)
        self.output_tab = ttk.Frame(center)
        for page, title in ((self.editor_tab, "口上 · 规范稿"), (self.mod_tab, "Mod 清单/规则"),
                            (self.source_tab, "ERB 转译"), (self.output_tab, "预览与交付")):
            center.add(page, text=title)
        self.tabs = center
        self.document_label = ttk.Label(self.editor_tab, text="尚未选择文档")
        self.document_label.pack(anchor="w", padx=6)
        bar = ttk.Frame(self.editor_tab)
        bar.pack(fill="x")
        for label, template in (("场景", "场景 GARDEN\n"), ("对白", "说 \n"),
                                ("条件", "若式 RESULT:0 == 1\n说 \n否则\n结束\n"),
                                ("等待", "等候\n"), ("输入", "输入整数\n"), ("调用", "调用 NAME\n")):
            ttk.Button(bar, text=label, command=lambda t=template: self.insert_template(t)).pack(side="left")
        self.text = self.text_box(self.editor_tab, undo=True)
        ttk.Label(self.editor_tab, text="规范稿直接编辑；复杂表达用源码。静态检查和行为证据分别显示。").pack(fill="x")

        mod_bar = ttk.Frame(self.mod_tab)
        mod_bar.pack(fill="x")
        ttk.Combobox(mod_bar, textvariable=self.mod_type, state="readonly",
                     values=tuple(("resource.background", "resource.table", "native_adapter", "rules"))).pack(side="left")
        ttk.Button(mod_bar, text="新建此类 Mod", command=self.new_mod).pack(side="left")
        ttk.Button(mod_bar, text="从当前清单载入", command=self.load_manifest).pack(side="left")
        ttk.Button(mod_bar, text="表单应用至草稿", command=self.apply_manifest_form).pack(side="left")
        fields = ttk.Frame(self.mod_tab, padding=8)
        fields.pack(fill="x")
        self.form = {}
        for line, key in enumerate(("schema", "id", "name", "version", "kind", "requires", "conflicts",
                                    "load_after", "save_binding", "capabilities", "entry")):
            ttk.Label(fields, text=key).grid(row=line, column=0, sticky="w")
            variable = tk.StringVar()
            ttk.Entry(fields, textvariable=variable).grid(row=line, column=1, sticky="ew", pady=2)
            self.form[key] = variable
        fields.columnconfigure(1, weight=1)
        ttk.Label(self.mod_tab, text="社区资源/适配器沿现有注册项；rules 仅离线组合。"
                  "表单不会自行授予规则、运行或存档权限。").pack(fill="x", padx=8)
        mod_actions = ttk.Frame(self.mod_tab)
        mod_actions.pack(fill="x")
        ttk.Button(mod_actions, text="选已有可信宿主 DLL", command=self.select_host).pack(side="left")
        ttk.Button(mod_actions, text="选官方包根（可选）", command=self.select_official).pack(side="left")
        ttk.Button(mod_actions, text="验证当前 Mod", command=self.validate_current_mod).pack(side="left")
        ttk.Button(mod_actions, text="导入图片", command=self.import_image).pack(side="left")
        ttk.Button(mod_actions, text="导出 Mod 候选", command=self.export_mod).pack(side="left")
        ttk.Button(mod_actions, text="组合规则包", command=self.compose_rules).pack(side="left")
        peers = ttk.Frame(self.mod_tab)
        peers.pack(fill="x", pady=4)
        ttk.Button(peers, text="添加社区依赖包", command=self.select_community).pack(side="left")
        ttk.Button(peers, text="清空", command=self.clear_community).pack(side="left")
        ttk.Label(peers, textvariable=self.community_label, wraplength=410).pack(side="left", fill="x", expand=True)

        source_bar = ttk.Frame(self.source_tab)
        source_bar.pack(fill="x")
        ttk.Button(source_bar, text="选授权只读源", command=self.open_source).pack(side="left")
        ttk.Button(source_bar, text='检查源清单', command=self.inspect_source).pack(side='left')
        ttk.Button(source_bar, text='核对候选覆盖', command=self.inspect_coverage).pack(side='left')
        ttk.Button(source_bar, text="转译所选口上", command=self.translate_selected).pack(side="left")
        ttk.Button(source_bar, text="另存候选到作者工程", command=self.import_candidate).pack(side="left")
        ttk.Button(source_bar, text="人工新建规范稿", command=self.new_document).pack(side="left")
        self.source_label = ttk.Label(self.source_tab, text="未选择来源；不会修改 ERB 原件。")
        self.source_label.pack(fill="x")
        ttk.Label(self.source_tab, text="实际变体路径（多个按分号分隔；可空）").pack(anchor="w")
        ttk.Entry(self.source_tab, textvariable=self.method_sources).pack(fill="x")
        self.sources = ttk.Treeview(self.source_tab, columns=("status",), height=5, show="tree headings")
        self.sources.heading("#0", text="来源路径")
        self.sources.heading("status", text="转译状态")
        self.sources.pack(fill="x")
        self.sources.bind("<<TreeviewSelect>>", self.select_source)
        comparison = ttk.Panedwindow(self.source_tab, orient="horizontal")
        comparison.pack(fill="both", expand=True)
        for side, title in (("original", "原始 ERB · 只读"), ("candidate_text", "原生规范候选 · 待行为验证")):
            pane = ttk.Frame(comparison)
            comparison.add(pane, weight=1)
            ttk.Label(pane, text=title).pack(anchor="w")
            setattr(self, side, self.text_box(pane, readonly=True))

        ttk.Label(self.output_tab, text="A 静态文字/条件 · B 合成展示（不执行脚本） · C 原生对拍（待实际证据）").pack(fill="x")
        out_bar = ttk.Frame(self.output_tab)
        out_bar.pack(fill="x")
        for label, fn in (("静态预览", self.preview), ("合成文字舞台", self.synthetic_preview),
                          ("构建规范候选", self.build_candidate), ("导出作者草稿 ZIP", self.export_draft)):
            ttk.Button(out_bar, text=label, command=fn).pack(side="left")
        self.output = self.text_box(self.output_tab, readonly=True)
        self.image_preview = ttk.Label(self.output_tab)
        self.image_preview.pack()

        ttk.Label(right, text="诊断 / 阻塞定位 / 修复指引").pack(anchor="w")
        self.issues = ttk.Treeview(right, columns=("level",), height=10, show="tree headings")
        self.issues.heading("#0", text="诊断")
        self.issues.heading("level", text="状态")
        self.issues.column("#0", width=165)
        self.issues.column("level", width=85)
        self.issues.pack(fill="both", expand=True)
        self.issues.bind("<<TreeviewSelect>>", self.select_issue)
        self.guide = self.text_box(right, readonly=True, height=10)
        ttk.Button(right, text="MCP 连接与授权", command=self.mcp_help).pack(fill="x")
        ttk.Button(right, text="查看恢复记录", command=self.recoveries).pack(fill="x")
        window.bind("<Control-s>", lambda _: self.save())
        window.after(100, self.poll)

    @staticmethod
    def text_box(parent, *, readonly=False, height=12, undo=False):
        holder = ttk.Frame(parent)
        holder.pack(fill="both", expand=True)
        text = tk.Text(holder, wrap="word", height=height, undo=undo, font=("TkFixedFont", 11))
        scroll = ttk.Scrollbar(holder, orient="vertical", command=text.yview)
        text.configure(yscrollcommand=scroll.set)
        scroll.pack(side="right", fill="y")
        text.pack(fill="both", expand=True)
        if readonly:
            text.configure(state="disabled")
        return text

    @staticmethod
    def put(widget, text, *, readonly=True):
        widget.configure(state="normal")
        widget.delete("1.0", "end")
        widget.insert("1.0", text)
        if readonly:
            widget.configure(state="disabled")

    def fail(self, error):
        details = getattr(error, 'details', None) or {}
        if 'validation' in details:
            self.present(details['validation'])
            return
        self.status.set(f"{getattr(error, 'code', 'error')}：{error}")
        self.show_diagnostics([{"code": getattr(error, "code", "error"), "severity": "blocked",
                                "message": str(error), "hint": "请核对当前路径、版本、权限及恢复记录后重试。"}])

    def available(self, write=False):
        if self.busy:
            self.status.set("正在检查／构建，请等待本次结果。")
            return False
        if self.service is None:
            self.status.set("请先新建或打开作者工程。")
            return False
        if write and not self.service.call("status")["writable"]:
            self.status.set("当前只读。请打开独立作者工程并明确允许写入。")
            return False
        return True

    def dirty(self):
        return self.document is not None and self.text.get("1.0", "end-1c") != self.document["text"]

    def discard_ok(self):
        return not self.dirty() or messagebox.askyesno("未保存修改", "丢弃尚未保存的缓冲？", parent=self.window)

    def new_project(self):
        if self.busy or not self.discard_ok():
            return
        parent = filedialog.askdirectory(parent=self.window, title="选择独立作者工程的父目录")
        if not parent:
            return
        name = simpledialog.askstring("新建工程", "新目录名", parent=self.window)
        if not name or Path(name).name != name or name in {".", ".."}:
            return
        try:
            self.adopt(EditorService.create_project(Path(parent) / name))
        except (AuthoringError, OSError) as error:
            self.fail(error)

    def open_project(self):
        if self.busy or not self.discard_ok():
            return
        path = filedialog.askdirectory(parent=self.window, title="打开作者工程（未知目录只读）")
        if not path:
            return
        try:
            service = EditorService(Path(path))
            if service.call("status")["project"] and messagebox.askyesno(
                    "写入授权", "允许编辑器修改此独立作者工程？原始游戏源仍只读。", parent=self.window):
                service = EditorService(Path(path), writable=True)
            self.adopt(service)
        except (AuthoringError, OSError) as error:
            self.fail(error)

    def adopt(self, service):
        self.service = service
        service.workspace.confirm = lambda review: self._confirm_diff(
            f"{review['project']} · {review['path']}\n{review['before_sha256']} → {review['after_sha256']}\n"
            + review['diff'] + '\n' + json.dumps(review, ensure_ascii=False, indent=2))
        self.clear_community()
        self.document = None
        self.text.configure(state="normal")
        self.put(self.text, "", readonly=False)
        self.source = self.source_inspection = self.candidate = None
        self.source_label.configure(text="未选择来源；不会修改 ERB 原件。")
        self.sources.delete(*self.sources.get_children())
        self.put(self.original, "")
        self.put(self.candidate_text, "")
        self.show_diagnostics([])
        self.refresh()

    def refresh(self):
        if not self.available():
            return
        try:
            state = self.service.call("status")
            self.rows = self.service.call("list_documents")["files"]
            self.filter_documents()
            mode = "可写" if state["writable"] else "只读"
            self.status.set(f"{state['root']} · {mode} · {len(self.rows)} 份文档")
            if self.document:
                self.status.set(self.status.get() + " · 当前缓冲未自动刷新")
        except (AuthoringError, OSError) as error:
            self.fail(error)

    def filter_documents(self):
        query = self.search.get().casefold().strip()
        self.documents.delete(*self.documents.get_children())
        for row in self.rows:
            if query in (row["path"] + " " + row["kind"]).casefold():
                self.documents.insert("", "end", iid=row["path"], text=row["path"], values=(row["kind"],))

    def select_document(self, _event=None):
        selected = self.documents.selection()
        if selected and self.available() and self.discard_ok():
            self.load_document(selected[0])

    def load_document(self, path):
        try:
            if Path(path).suffix.casefold() in {".png", ".jpg", ".webp"}:
                self.show_image(path)
                return
            try:
                document = self.service.call("read", path=path)
            except AuthoringError as error:
                if error.code != "encoding":
                    raise
                encoding = simpledialog.askstring("选择编码", "实际编码（如 cp932、gbk）", parent=self.window)
                if not encoding:
                    return
                document = self.service.call("read", path=path, encoding=encoding)
            self.document = document
            self.last_receipt = None
            writable = self.service.call("status")["writable"]
            self.put(self.text, document["text"], readonly=not writable)
            self.document_label.configure(text=f"{path} · {document['kind']} · {document['revision'][:12]}")
            if document["kind"] == "mod_manifest":
                self.load_manifest()
                self.tabs.select(self.mod_tab)
            else:
                self.tabs.select(self.editor_tab)
            self.show_diagnostics([])
        except (AuthoringError, OSError) as error:
            self.fail(error)

    @staticmethod
    def source_root(path):
        root = Path(path).resolve()
        if any(part.casefold() in {".eratw-next", "exports", ".git"} for part in root.parts):
            raise AuthoringError("path", "内部元数据、导出目录和 Git 目录不能作为稿件来源。")
        return root

    @staticmethod
    def selected_bytes(root, name):
        candidate = Path(name)
        if candidate.is_symlink():
            raise AuthoringError("path", "不导入文件链接。")
        path = candidate.resolve()
        if not path.is_relative_to(root) or any(part.casefold() in {".eratw-next", "exports", ".git"}
                                                 for part in path.relative_to(root).parts):
            raise AuthoringError("path", "只导入明确选定目录内的合法成员。")
        if not path.is_file() or path.stat().st_size > 64 * 1024 * 1024:
            raise AuthoringError("path", "选择合法且大小受限的文件。")
        return path.relative_to(root).as_posix(), path.read_bytes()

    def import_files(self):
        if not self.available(write=True) or not self.discard_ok():
            return
        root = filedialog.askdirectory(parent=self.window, title="选择获准读取的旧稿/作者副本目录")
        if not root:
            return
        try:
            source = self.source_root(root)
            selected = filedialog.askopenfilenames(parent=self.window, initialdir=source,
                title="只选择需要复制的作者成员；不递归复制源树",
                filetypes=[("作者稿件/资源", "*.erb *.erh *.story *.csv *.json *.png *.jpg *.webp")])
            if not selected:
                return
            prefix = simpledialog.askstring("导入文件", "作者工程中的目标子目录（空为根）",
                                            initialvalue="imported", parent=self.window)
            if prefix is None:
                return
            imported = []
            for name in selected:
                relative, data = self.selected_bytes(source, name)
                target = prefix.rstrip("/") + "/" + relative if prefix else relative
                if not messagebox.askyesno("另存原字节", f"导入 {relative} 到 {target}？原件不受修改。", parent=self.window):
                    continue
                imported.append(self.service.import_selected(target, relative, data, sha256(data).hexdigest()))
            self.refresh()
            self.put(self.output, json.dumps(imported, ensure_ascii=False, indent=2))
            self.tabs.select(self.output_tab)
        except (AuthoringError, OSError) as error:
            self.fail(error)

    def import_image(self):
        if not self.available(write=True) or not self.document or self.document["kind"] != "mod_manifest":
            self.status.set("请先选择目标 Mod 清单。")
            return
        path = filedialog.askopenfilename(parent=self.window, title="选择授权图片",
                                          filetypes=[("图片", "*.png *.jpg *.webp")])
        if not path:
            return
        try:
            package = Path(self.document["path"]).parent.as_posix()
            name = simpledialog.askstring("导入原图", "相对模组目录的新文件名", initialvalue=Path(path).name,
                                          parent=self.window)
            if not name:
                return
            source = Path(path)
            if source.is_symlink() or source.stat().st_size > 12 * 1024 * 1024:
                raise AuthoringError("resource", "请选择合法图片且不超过 12 MiB。")
            self.service.call("create_resource", path=package + "/" + name,
                              content_base64=base64.b64encode(source.read_bytes()).decode("ascii"))
            self.refresh()
            self.status.set("图片原字节已导入；请在 manifest 的 entry.path 选择此相对文件。")
        except (OSError, AuthoringError) as error:
            self.fail(error)

    def show_image(self, path):
        # Decode in the author window for visual preview; real host mount
        # acceptance is a different operation.
        self.document = None
        self.put(self.text, "", readonly=True)
        self.document_label.configure(text=f"{path} · 图片资源")
        result = self.service.call("read_resource", path=path)
        data = result.pop("content_base64")
        self.image_preview.configure(image="")
        self.preview_image = None
        try:
            self.preview_image = tk.PhotoImage(data=data)
        except tk.TclError:
            try:
                from PIL import Image, ImageTk
                from io import BytesIO
                with Image.open(BytesIO(base64.b64decode(data))) as image:
                    image.thumbnail((500, 350))
                    self.preview_image = ImageTk.PhotoImage(image.copy())
            except (ImportError, OSError, ValueError, tk.TclError):
                self.preview_image = None
        if self.preview_image is not None:
            self.image_preview.configure(image=self.preview_image)
        self.put(self.output, json.dumps(result, ensure_ascii=False, indent=2) +
                 ("\n本地预览（不是宿主解码/挂载验收）。" if self.preview_image
                  else "\n当前作者界面没有可用的此格式解码器；原图保留，宿主仍待验证。"))
        self.tabs.select(self.output_tab)

    def export_mod(self):
        if not self.available(write=True) or not self.document or self.dirty() or self.document["kind"] != "mod_manifest":
            self.status.set("请选择并保存 Mod 清单。")
            return
        try:
            package = Path(self.document["path"]).parent.as_posix()
            selected = self.service.call("inspect_mod_files", package=package)
            output = simpledialog.askstring("导出 Mod 候选", "新目录名（置于作者工程 exports/ 内）",
                                            initialvalue=Path(package).name, parent=self.window)
            if not output or Path(output).name != output or output in {".", ".."}:
                return
            if not messagebox.askyesno("核对候选成员", "\n".join(selected["files"]) +
                "\n只输出声明成员，不安装游戏。宿主解析/挂载及行为须分别验证。", parent=self.window):
                return
            package_root = self.service.root / package
            host, official = self.host_assembly, self.official_root
            root, peers = self.service.root, self.selected_community(package)
            self.submit(lambda: translation.validate_mod(package_root, assembly_path=host, official_root=official,
                            project_root=root, community_packages=peers),
                        lambda result: self._export_reviewed_mod(package, output, selected, result))
        except (OSError, AuthoringError) as error:
            self.fail(error)

    def _export_reviewed_mod(self, package, output, selected, validation):
        try:
            if validation.get("status") == "blocked":
                self.status.set("模组检查有阻塞；修正后重试候选导出。")
                return
            if validation.get("manifest_revision") != selected["manifest_revision"]:
                raise AuthoringError("conflict", "清单校验与待导出的修订不一致。")
            peer_proof = validation.get("host_result", {}).get("proof", {}).get("selected_community", [])
            for row in peer_proof:
                actual = self.service.call("read", path=row["path"])["revision"]
                if actual != row["manifest_revision"]:
                    raise AuthoringError("conflict", "所选社区依赖包清单已变化；重新核对组合。")
            result = self.service.call("export_mod", package=package, output="exports/" + output,
                                       expected_revisions=selected["files"])
            self.present({**result, "host_validation": validation,
                          "diagnostics": validation.get("diagnostics", [])})
        except (OSError, AuthoringError) as error:
            self.fail(error)

    def new_document(self):
        if not self.available(write=True) or not self.discard_ok():
            return
        name = simpledialog.askstring("新建规范稿/文档", "相对路径（如 story/garden.story）", parent=self.window)
        if not name:
            return
        content = "场景 GARDEN\n说 \n" if name.casefold().endswith(".story") else ""
        try:
            self.service.call("create_document", path=name, text=content)
            self.refresh()
            self.load_document(name)
        except (AuthoringError, OSError) as error:
            self.fail(error)

    def insert_template(self, template):
        if self.document and self.document["kind"] == "story" and self.available(write=True):
            self.text.insert("insert", template)
            self.text.focus_set()
        else:
            self.status.set("请先选择可写的原生 .story 规范稿。")

    def _confirm_diff(self, difference):
        dialog = tk.Toplevel(self.window)
        dialog.title("确认这次完整差异")
        dialog.transient(self.window)
        dialog.geometry("900x560")
        dialog.grab_set()
        value = tk.BooleanVar(value=False)
        view = self.text_box(dialog, readonly=True)
        self.put(view, difference or "没有字节变化。")
        bar = ttk.Frame(dialog)
        bar.pack(fill="x")
        def approve():
            value.set(True)
            dialog.destroy()
        ttk.Button(bar, text="确认保存", command=approve).pack(side="right")
        ttk.Button(bar, text="取消", command=dialog.destroy).pack(side="right")
        self.window.wait_window(dialog)
        return value.get()

    def save(self):
        if not self.available(write=True) or self.document is None:
            return
        try:
            doc = self.document
            arguments = {"path": doc["path"], "expected_revision": doc["revision"],
                         "encoding": doc["encoding"], "edits": buffer_edits(doc, self.text.get("1.0", "end-1c"))}
            proposal = self.service.call("propose", **arguments)
            if 'review' not in proposal and not self._confirm_diff(proposal['diff']):
                return
            receipt = self.service.call("apply", **arguments, proposal_id=proposal["proposal_id"])
            self.document = self.service.call("read", path=doc["path"], encoding=doc["encoding"])
            self.last_receipt = {**receipt, "before_revision": doc["revision"]}
            self.put(self.text, self.document["text"], readonly=False)
            self.document_label.configure(text=f"{doc['path']} · {self.document['revision'][:12]} · 已保存草稿")
            self.show_diagnostics(receipt['validation']['diagnostics'])
            self.put(self.output, json.dumps(receipt, ensure_ascii=False, indent=2))
            self.status.set(f"草稿已保存 · {receipt['validation']['status']} · 行为未验证")
        except (AuthoringError, OSError) as error:
            self.fail(error)

    def restore(self):
        if not self.available(write=True) or not self.document or not self.discard_ok():
            return
        receipt = self.last_receipt
        if not receipt or not receipt.get("backup"):
            self.status.set("本窗口没有最近成功的修改备份；请查看恢复记录。")
            return
        if not messagebox.askyesno("确认恢复", "按当前修订恢复上一保存前的版本？", parent=self.window):
            return
        try:
            doc = self.document
            result = self.service.call("restore", path=doc["path"], expected_revision=doc["revision"],
                                       backup_revision=receipt["before_revision"], encoding=doc["encoding"])
            self.load_document(doc["path"])
            self.put(self.output, json.dumps(result, ensure_ascii=False, indent=2))
        except (AuthoringError, OSError) as error:
            self.fail(error)

    def recoveries(self):
        if not self.available() or not self.document:
            return
        try:
            doc = self.document
            result = self.service.call("recoveries", path=doc["path"])
            self.put(self.output, json.dumps(result, ensure_ascii=False, indent=2))
            self.tabs.select(self.output_tab)
        except (AuthoringError, OSError) as error:
            self.fail(error)

    def new_mod(self):
        if not self.available(write=True) or not self.discard_ok():
            return
        name = simpledialog.askstring("新建 Mod", "作者包目录（如 mods/demo.notes）", parent=self.window)
        if not name:
            return
        try:
            document = name.rstrip("/") + "/manifest.json"
            draft = manifest_template(self.mod_type.get())
            self.service.call("create_document", path=document,
                              text=json.dumps(draft, ensure_ascii=False, indent=2) + "\n")
            if self.mod_type.get() == "rules":
                rules = "@MOD_GARDEN\nPRINTL Garden\n"
                self.service.call("create_document", path=name.rstrip("/") + "/rules.erb", text=rules)
            self.refresh()
            self.load_document(document)
        except (AuthoringError, OSError) as error:
            self.fail(error)

    def load_manifest(self):
        if not self.document or self.document["kind"] != "mod_manifest":
            self.status.set("请选择 manifest.json 清单。")
            return
        try:
            data = json.loads(self.text.get("1.0", "end-1c"))
            for key, widget in self.form.items():
                value = data.get(key, "")
                widget.set(value if isinstance(value, str) else json.dumps(value, ensure_ascii=False))
        except (ValueError, AttributeError) as error:
            self.fail(error)

    def apply_manifest_form(self):
        if not self.available(write=True) or not self.document or self.document["kind"] != "mod_manifest":
            return
        try:
            fields = manifest_from_fields({key: variable.get() for key, variable in self.form.items()})
            current = json.loads(self.text.get("1.0", "end-1c"))
            extra = current.keys() - fields.keys()
            if extra and not messagebox.askyesno("清单字段变化", f"替换并移除非规范字段：{', '.join(extra)}？",
                                                 parent=self.window):
                return
            self.put(self.text, json.dumps(fields, ensure_ascii=False, indent=2) + "\n", readonly=False)
            self.tabs.select(self.editor_tab)
            self.status.set("表单已写入缓冲，尚未保存或验证。请检查差异。")
        except (AuthoringError, ValueError, AttributeError) as error:
            self.fail(error)

    def select_host(self):
        path = filedialog.askopenfilename(parent=self.window, title="选择已构建的可信宿主程序集",
                                          filetypes=[("DLL", "*.dll")])
        if path:
            self.host_assembly = Path(path)
            self.status.set("已选择宿主验证器；不会启动游戏。")

    def select_official(self):
        path = filedialog.askdirectory(parent=self.window, title="选择实际官方模组根")
        if path:
            self.official_root = Path(path)

    def select_community(self):
        if not self.available():
            return
        path = filedialog.askdirectory(parent=self.window, initialdir=self.service.root,
                                        title="选同一作者工程中的其他社区 Mod 目录")
        if not path:
            return
        try:
            root = self.source_root(path)
            if not root.is_relative_to(self.service.root) or root == self.service.root:
                raise AuthoringError("path", "社区依赖仅限当前独立作者工程中的明确包目录。")
            relative = root.relative_to(self.service.root).as_posix()
            self.service.call("read", path=relative + "/manifest.json")
            if relative not in self.community_packages:
                self.community_packages.append(relative)
            self.community_label.set("；".join(self.community_packages))
        except (AuthoringError, OSError) as error:
            self.fail(error)

    def clear_community(self):
        self.community_packages = []
        self.community_label.set("未选择其他社区依赖包")

    def selected_community(self, package):
        # No discovery scan; only explicitly selected peers in this project.
        return [path for path in self.community_packages if path != package]

    def validate_current_mod(self):
        if not self.available() or not self.document or self.document["kind"] != "mod_manifest" or self.dirty():
            self.status.set("请选中并先保存当前 Mod 清单。")
            return
        package = (self.service.root / self.document["path"]).parent
        host, official = self.host_assembly, self.official_root
        root = self.service.root
        peers = self.selected_community(package.relative_to(root).as_posix())
        self.submit(lambda: translation.validate_mod(package, assembly_path=host, official_root=official,
                                                      project_root=root, community_packages=peers))

    def open_source(self):
        if not self.available():
            return
        path = filedialog.askdirectory(parent=self.window, title="选择授权 ERB/依赖只读来源")
        if path:
            try:
                self.source = EditorService(self.source_root(path))
                self.source_inspection = self.candidate = None
                self.sources.delete(*self.sources.get_children())
                self.put(self.original, "")
                self.put(self.candidate_text, "")
                self.source_label.configure(text=f"只读源：{path}")
            except (AuthoringError, OSError) as error:
                self.fail(error)

    def variants(self):
        return tuple(p.strip() for p in self.method_sources.get().split(";") if p.strip()) or None

    def inspect_coverage(self):
        if self.busy:
            return
        folder = filedialog.askdirectory(parent=self.window, title='选择候选目录，同时核对同级汇总与跳过表')
        if folder:
            self.submit(lambda: translation.inspect_candidate(Path(folder)))

    def inspect_source(self):
        if not self.available() or not self.source:
            self.status.set("请先选择只读 ERB 来源。")
            return
        source, variants = self.source.root, self.variants()
        self.submit(lambda: translation.inspect_source(source, method_source=variants), self.index_source)

    def index_source(self, result):
        self.source_inspection = result
        self.candidate = None
        self.sources.delete(*self.sources.get_children())
        for row in result.get("files", []):
            path = row["source_path"]
            if path.casefold().endswith(".erb"):
                self.sources.insert("", "end", iid=path, text=path, values=(row["status"],))

    def select_source(self, _event=None, *, keep_diagnostics=False):
        selected = self.sources.selection()
        if not selected or not self.source or self.busy:
            return
        try:
            self.candidate = None
            self.put(self.candidate_text, "")
            row = next(row for row in self.source_inspection["files"] if row["source_path"] == selected[0])
            doc = self.source.call("read", path=selected[0], encoding=row.get("encoding"))
            if doc["revision"] != row["source_revision"]:
                raise AuthoringError("conflict", "只读源版本已变化，请重新检查。")
            self.put(self.original, doc["text"])
            if not keep_diagnostics:
                self.show_diagnostics([{**issue, "revision": row["source_revision"]}
                                       for issue in row.get("diagnostics", [])])
        except (AuthoringError, OSError) as error:
            self.fail(error)

    def translate_selected(self):
        selected = self.sources.selection()
        if not self.available() or not self.source or not selected:
            return
        source, path, variants = self.source.root, selected[0], self.variants()
        self.submit(lambda: translation.translate(source, path, method_source=variants),
                    lambda result: self.show_candidate({**result, "method_source": list(variants or ())}))

    def show_candidate(self, result):
        self.candidate = result
        self.put(self.candidate_text, result.get("candidate_text",
                 "未生成可执行规范稿；查看诊断后人工改写，保留原始来源。"))

    def import_candidate(self):
        if not self.available(write=True) or not self.candidate or "candidate_text" not in self.candidate:
            self.status.set("尚无自动生成的候选；阻塞项可人工新建规范稿。")
            return
        if not self.candidate.get("input_id") or list(self.variants() or ()) != self.candidate.get("method_source"):
            self.status.set("来源或实际变体已变化，先重新生成候选。")
            return
        result = self.candidate
        source, variants = self.source.root, self.variants()
        # Recheck the exact dependency inventory and selected variant before
        # publishing a detached candidate. Source bytes are never changed.
        self.submit(lambda: translation.inspect_source(source, method_source=variants),
                    lambda current: self._import_verified(result, current))

    def _import_verified(self, result, current):
        try:
            if any(current.get(key) != result.get(key) for key in ("input_id", "compiler", "ir")):
                raise AuthoringError("conflict", "来源/依赖或编译器版本已变化；重新生成候选。")
            row = next((r for r in current.get("files", []) if r["source_path"] == result["source_path"]), None)
            if row is None or row["source_revision"] != result["source_revision"] or row["status"] != "generated":
                raise AuthoringError("conflict", "该口上来源/状态已变化；重新生成候选。")
            if list(self.variants() or ()) != result.get("method_source"):
                raise AuthoringError("conflict", "实际变体已变化；重新生成候选。")
            default = "story/" + str(Path(result["source_path"]).with_suffix(".story")).replace("\\", "/")
            path = simpledialog.askstring("另存独立规范候选", "作者工程内相对路径", initialvalue=default,
                                          parent=self.window)
            if not path or not path.casefold().endswith(".story"):
                return
            header = result.get("shared_header", "")
            header_path = "story/shared.erh"
            if header:
                try:
                    current_header = self.service.call("read", path=header_path)
                    if current_header["text"] != header:
                        raise AuthoringError("conflict", "共享声明不同，请人工合流后再导入。")
                    header = ""
                except AuthoringError as error:
                    if error.code != "missing":
                        raise
            if not messagebox.askyesno("确认导入", "另存规范稿及必要共享声明；行为仍待对拍。", parent=self.window):
                return
            if not self.discard_ok():
                return
            original = self.source.workspace.path(result['source_path']).read_bytes()
            if sha256(original).hexdigest() != result['source_revision']:
                raise AuthoringError('WRITE_CONFLICT', '原稿已变更，重新生成候选。')
            if self.service._document(path)[0].exists():
                raise AuthoringError('exists', '请选择尚不存在的候选目标。')
            if header:
                self.service.call('create_document', path=header_path, text=header)
            self.service.workspace.bind_faithful(path, original, source_path=result['source_path'])
            self.service.call('create_document', path=path, text=result['candidate_text'])
            self.refresh()
            self.load_document(path)
        except (AuthoringError, OSError) as error:
            self.fail(error)

    def _choose_project_source(self):
        directory = filedialog.askdirectory(parent=self.window, initialdir=self.service.root,
                                             title="选择作者工程内完整规范稿/依赖根")
        if not directory:
            return None
        source = self.source_root(directory)
        if not source.is_relative_to(self.service.root):
            raise AuthoringError("path", "请选择作者工程中的规范稿来源。")
        return source

    def check_document(self):
        if not self.available() or not self.document:
            return
        if self.document['kind'] == 'mod_manifest' and not self.dirty():
            return self.validate_current_mod()
        try:
            doc = self.document
            edits = buffer_edits(doc, self.text.get('1.0', 'end-1c'))
            self.submit(lambda: self.service.call('check', path=doc['path'], encoding=doc['encoding'],
                                                  expected_revision=doc['revision'], edits=edits))
        except (OSError, AuthoringError) as error:
            self.fail(error)

    def build_candidate(self):
        if not self.available(write=True) or self.dirty():
            self.status.set("请先保存工程草稿。")
            return
        try:
            root = self._choose_project_source()
            if root is None:
                return
            output = filedialog.asksaveasfilename(parent=self.window, title="新原生候选输出（源树外）",
                                                  defaultextension=".json", filetypes=[("Native pack", "*.json")])
            if output:
                self.submit(lambda: translation.build_candidate(root, Path(output), drafts=True))
        except (AuthoringError, OSError) as error:
            self.fail(error)

    def compose_rules(self):
        if not self.available(write=True) or self.dirty() or not self.source:
            self.status.set("先保存规则稿并选择授权的底包 ERB 来源。")
            return
        base = filedialog.askopenfilename(parent=self.window, title="选择对应的原生底包 native.json")
        if not base:
            return
        packages = []
        while True:
            package = filedialog.askdirectory(parent=self.window, initialdir=self.service.root,
                                               title="选择作者规则包目录")
            if not package:
                return
            resolved = Path(package).resolve()
            if not resolved.is_relative_to(self.service.root):
                self.status.set("规则包必须位于已选作者工程中。")
                return
            if resolved not in packages:
                packages.append(resolved)
            if not messagebox.askyesno("多个规则包", "继续选择需要共同组合的规则包？", parent=self.window):
                break
        parent = filedialog.askdirectory(parent=self.window, title="选择新的规则组合输出的父目录")
        if not parent:
            return
        name = simpledialog.askstring("规则组合", "新输出目录名", parent=self.window)
        if not name or Path(name).name != name or name in {".", ".."}:
            return
        source, variants = self.source.root, self.variants()
        self.base_pack = Path(base)
        self.submit(lambda: translation.build_rule_profile(source, Path(base), packages,
                    Path(parent) / name, method_source=variants))

    def export_draft(self):
        if not self.available(write=True) or self.dirty():
            return
        name = simpledialog.askstring("导出作者投稿稿", "新 ZIP 文件名", initialvalue="author-draft.zip",
                                      parent=self.window)
        if not name or Path(name).name != name:
            return
        identity = [simpledialog.askstring("投稿信息", key, parent=self.window)
                    for key in ("作者", "许可", "来源基准及版本")]
        if not all(identity):
            return
        try:
            rows = self.service.call("list_documents")
            if any(row.get("code") != "encoding" for row in rows["errors"]):
                raise AuthoringError("export", "存在无法读出的文档，请核对后再导出。")
            files = {row["path"]: row["revision"] for row in rows["files"]}
            if not messagebox.askyesno("稿件文件", "\n".join(files) + "\n仅投稿草稿，并非可安装 Mod。",
                                       parent=self.window):
                return
            result = self.service.call("export", files=files, output="exports/" + name, author=identity[0],
                                       license=identity[1], baseline=identity[2])
            self.present(result)
        except (OSError, AuthoringError) as error:
            self.fail(error)

    def preview(self):
        if self.document:
            self.put(self.output, "A · 当前缓冲静态阅读（未执行、未证明可达）\n\n"
                     + self.text.get("1.0", "end-1c"))
            self.tabs.select(self.output_tab)

    def synthetic_preview(self):
        if self.document and self.document["kind"] == "story":
            preview = literal_preview(self.text.get("1.0", "end-1c"))
            self.put(self.output, "B · 仅合成字面对白展示，未判定分支、条件、角色或结算\n\n"
                     + (preview or "无字面对白。"))
            self.tabs.select(self.output_tab)

    def submit(self, operation, callback=None):
        if self.busy:
            return
        self.busy = True
        self.status.set("正在执行当前真实检查或构建；不自动开启另一批。")
        def run():
            try:
                self.jobs.put((True, operation(), callback))
            except Exception as error:
                self.jobs.put((False, error, callback))
        threading.Thread(target=run, daemon=True).start()

    def poll(self):
        try:
            ok, payload, callback = self.jobs.get_nowait()
        except queue.Empty:
            pass
        else:
            self.busy = False
            if ok:
                self.present(payload, show_output=callback is None)
                if callback:
                    callback(payload)
            else:
                self.fail(payload)
        self.window.after(100, self.poll)

    def present(self, result, show_output=True):
        files = result.get('files', [])
        revisions = (files if isinstance(files, dict) else
                     {row["source_path"]: row["source_revision"] for row in files})
        if result.get("source_path"):
            revisions[result["source_path"]] = result.get("source_revision")
        self.show_diagnostics([{**issue.get('source', {}), **issue,
                                'revision': revisions.get(issue.get('path'), result.get('revision'))}
                               for issue in result.get('diagnostics', [])])
        # Avoid duplicating entire import text / inventory in the receipt.
        visible = {key: value for key, value in result.items() if key not in ("candidate_text", "shared_header")
                   and (key != "files" or isinstance(value, dict))}
        self.put(self.output, json.dumps(visible, ensure_ascii=False, indent=2))
        self.status.set(f"{result.get('status', result.get('kind', '完成'))} · "
                        f"行为：{result.get('behavior', '未验证')} · Phase A：{result.get('phase_a_passed', False)} · 全部完成：{result.get('complete', False)}")
        if show_output:
            self.tabs.select(self.output_tab)

    def show_diagnostics(self, issues):
        self.diagnostics = issues
        self.issues.delete(*self.issues.get_children())
        self.put(self.guide, "没有当前诊断记录；不代表实际行为通过。")
        for index, item in enumerate(issues):
            self.issues.insert("", "end", iid=str(index), text=item.get("code", "unknown"),
                               values=(item.get("severity", "unknown"),))

    def select_issue(self, _event=None):
        choice = self.issues.selection()
        if not choice:
            return
        item = self.diagnostics[int(choice[0])]
        path, line = item.get("path"), item.get("line")
        self.put(self.guide, f"{item.get('message', '')}\n位置：{path or '未确定'}:{line or '—'}\n"
                 f"依赖：{item.get('via') or '—'}\n修复指引：{item.get('hint', '查询实际后端错误和支持范围。')}")
        if (self.document and self.document["path"] == path and item.get("revision") == self.document["revision"]
                and type(line) is int and line > 0):
            self.tabs.select(self.editor_tab)
            self.text.see(f"{line}.0")
        elif (path and self.sources.exists(path) and type(line) is int and line > 0
              and item.get("revision") and any(row["source_path"] == path and row["source_revision"] == item["revision"]
                  for row in (self.source_inspection or {}).get("files", []))):
            self.tabs.select(self.source_tab)
            if self.sources.selection() == (path,):
                self.select_source(keep_diagnostics=True)
                self.original.see(f"{line}.0")
            else:
                self.sources.selection_set(path)
                self.select_source(keep_diagnostics=True)
                self.original.see(f"{line}.0")

    def mcp_help(self):
        if not self.available():
            return
        command = f'python -m tools.authoring.editor_mcp --workspace "{self.service.root}"'
        for option, value in (("--source", self.source.root if self.source else None),
                              ("--base", self.base_pack), ("--assembly-path", self.host_assembly),
                              ("--official-root", self.official_root)):
            if value:
                command += f' {option} "{value}"'
        for value in self.variants() or ():
            command += f' --method-source "{value}"'
        self.put(self.guide, "为外部 AI 配置 stdio MCP：\n" + command
                 + "\n默认只读；只有用户明确允许独立作者工程写入时才加 --allow-write。"
                 "\n先读、再提议、经授权写。游戏输入授权独立。未连接/未授权不影响人工工作。")

    def legacy(self):
        if self.busy or not self.discard_ok():
            return
        from .panel import Panel
        Panel(tk.Toplevel(self.window))

    def close(self):
        if not self.busy and self.discard_ok():
            self.window.destroy()
