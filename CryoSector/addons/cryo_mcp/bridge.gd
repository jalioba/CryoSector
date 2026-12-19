@tool
extends EditorPlugin

# Only the editor processes requests. Atomic renames avoid reading partial JSON.
const BOX := "res://.godot/cryo_mcp/"
const TYPES := ["Control","Panel","ColorRect","VBoxContainer","HBoxContainer","Label","Button","TextureRect","Node2D","Sprite2D","Camera2D","CanvasLayer","MarginContainer"]
var delay := 0.0

func _enter_tree():
    DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(BOX))
    print("Cryo MCP ready")

func _process(delta):
    delay += delta
    if delay < 0.1:
        return
    delay = 0
    for file in DirAccess.get_files_at(BOX):
        if not file.ends_with(".request"):
            continue
        var path := BOX + file
        if DirAccess.rename_absolute(path, path+".busy") != OK:
            continue
        var req = JSON.parse_string(FileAccess.get_file_as_string(path+".busy"))
        DirAccess.remove_absolute(path+".busy")
        if not req is Dictionary or req.get("expires",0) < Time.get_unix_time_from_system():
            continue
        var result = dispatch(req)
        var stream = FileAccess.open(path+".tmp",FileAccess.WRITE)
        stream.store_string(JSON.stringify(result))
        stream.close()
        DirAccess.rename_absolute(path+".tmp",path+".reply")

func describe(node, depth, rows):
    if depth > 16 or rows.size() >= 250:
        return
    var row = {"name":node.name,"type":node.get_class(),"depth":depth}
    if node is Label or node is Button:
        row.text = node.text.left(256)
    if node is Control:
        row.rect = str(node.get_rect())
    rows.append(row)
    for child in node.get_children():
        describe(child,depth+1,rows)

func dispatch(req):
    var root = EditorInterface.get_edited_scene_root()
    match req.op:
        "status":
            return {"version":Engine.get_version_info().string,"project":ProjectSettings.globalize_path("res://"),"scene":root.scene_file_path if root else ""}
        "tree":
            if not root:
                return {"error":"No edited scene"}
            var rows = []
            describe(root,0,rows)
            return {"nodes":rows,"selected":EditorInterface.get_selection().get_selected_nodes().map(func(n): return str(n.name))}
        "create","open":
            var id = req.scene
            if not id.is_valid_identifier() or id.length()>64:
                return {"error":"Invalid scene name"}
            var path = "res://scenes/"+id+".tscn"
            if req.op=="create":
                if FileAccess.file_exists(path) or req.type not in TYPES:
                    return {"error":"Scene exists or unsupported root"}
                var node = ClassDB.instantiate(req.type)
                node.name = id
                var packed = PackedScene.new()
                var err = packed.pack(node)
                node.free()
                if err!=OK or ResourceSaver.save(packed,path)!=OK:
                    return {"error":"Cannot save scene"}
            if not FileAccess.file_exists(path):
                return {"error":"Missing scene"}
            EditorInterface.open_scene_from_path(path)
            return {"opened":path}
    if not root or root.scene_file_path != "res://scenes/"+req.scene+".tscn" or not req.scene.is_valid_identifier():
        return {"error":"Open the requested scene first"}
    if req.op=="save":
        return {"saved":root.scene_file_path} if EditorInterface.save_scene()==OK else {"error":"Save failed"}
    var target = root
    if req.path!="":
        for part in req.path.split("/"):
            if not part.is_valid_identifier():
                return {"error":"Invalid node path"}
            target=target.get_node_or_null(NodePath(part))
            if not target or target.owner!=root:
                return {"error":"Node not owned by scene"}
    var undo=get_undo_redo()
    if req.op=="add":
        if req.type not in TYPES or not req.child.is_valid_identifier() or target.has_node(NodePath(req.child)):
            return {"error":"Invalid type or duplicate child"}
        var child = ClassDB.instantiate(req.type)
        child.name=req.child
        undo.create_action("MCP add "+req.child,UndoRedo.MERGE_DISABLE,root)
        undo.add_do_method(target,"add_child",child)
        undo.add_do_property(child,"owner",root)
        undo.add_do_reference(child)
        undo.add_undo_method(target,"remove_child",child)
    elif req.op=="edit" and target is Control:
        var values = {}
        if req.text!=null and (target is Label or target is Button):
            values.text=req.text
        if req.rect!=null and req.rect.size()==4:
            values.position=Vector2(req.rect[0],req.rect[1])
            values.size=Vector2(req.rect[2],req.rect[3])
        if req.color!=null and target is ColorRect:
            values.color=Color.from_string(req.color,Color.BLACK)
        if req.font_size!=null and (target is Label or target is Button):
            values["theme_override_font_sizes/font_size"]=int(req.font_size)
        if values.is_empty():
            return {"error":"No applicable property"}
        undo.create_action("MCP edit "+str(target.name),UndoRedo.MERGE_DISABLE,root)
        for key in values:
            undo.add_do_property(target,key,values[key])
            undo.add_undo_property(target,key,target.get(key))
    else:
        return {"error":"Unsupported operation"}
    undo.commit_action()
    return {"changed":true,"save_required":true}
