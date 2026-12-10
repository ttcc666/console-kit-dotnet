# 上游 UI 方法说明

七个控件的源文件由 verify-controls.mjs 校验 SHA-256。下列条目与源码中的组件一一对应。

## alert-dialog.tsx

### AlertDialog

提供确认对话框状态，关联触发按钮、标题、内容与确认或取消动作。

- 参数 props，构造 AlertDialog 的属性对象。 转交给 AlertDialogPrimitive.Root 的其余属性，包括该元素支持的事件与可访问性属性。
- 返回值为以 AlertDialogPrimitive.Root 为根的界面节点。

### AlertDialogTrigger

触发对应的确认对话框，由 Radix 管理展开状态和焦点。

- 参数 props，构造 AlertDialogTrigger 的属性对象。 转交给 AlertDialogPrimitive.Trigger 的其余属性，包括该元素支持的事件与可访问性属性。
- 返回值为以 AlertDialogPrimitive.Trigger 为根的界面节点。

### AlertDialogPortal

将确认对话框的遮罩和内容挂载至 portal 容器。

- 参数 props，构造 AlertDialogPortal 的属性对象。 转交给 AlertDialogPrimitive.Portal 的其余属性，包括该元素支持的事件与可访问性属性。
- 返回值为以 AlertDialogPrimitive.Portal 为根的界面节点。

### AlertDialogOverlay

用覆盖视口的遮罩标示正在等待确认，随开合状态播放动画。

- 参数 props，构造 AlertDialogOverlay 的属性对象。 转交给 AlertDialogPrimitive.Overlay 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 返回值为以 AlertDialogPrimitive.Overlay 为根的界面节点。

### AlertDialogContent

组合 portal、遮罩和居中确认面板，承载标题、说明及操作。

- 参数 props，构造 AlertDialogContent 的属性对象。 转交给 AlertDialogPrimitive.Content 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 返回值为以 AlertDialogPortal 为根的界面节点。

### AlertDialogHeader

在确认对话框顶部排列标题和说明，根据断点调整对齐方式。

- 参数 props，构造 AlertDialogHeader 的属性对象。 转交给 div 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 返回值为以 div 为根的界面节点。

### AlertDialogFooter

在小屏上反向纵排操作按钮，宽屏下靠末端横排。

- 参数 props，构造 AlertDialogFooter 的属性对象。 转交给 div 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 返回值为以 div 为根的界面节点。

### AlertDialogTitle

为确认对话框提供可访问名称并应用标题排版。

- 参数 props，构造 AlertDialogTitle 的属性对象。 转交给 AlertDialogPrimitive.Title 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 返回值为以 AlertDialogPrimitive.Title 为根的界面节点。

### AlertDialogDescription

提供与确认对话框关联的说明文本，让辅助技术能朗读操作影响。

- 参数 props，构造 AlertDialogDescription 的属性对象。 转交给 AlertDialogPrimitive.Description 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 返回值为以 AlertDialogPrimitive.Description 为根的界面节点。

### AlertDialogAction

使用主按钮样式呈现确认动作，选择后由底层控件关闭对话框。

- 参数 props，构造 AlertDialogAction 的属性对象。 转交给 AlertDialogPrimitive.Action 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 返回值为以 AlertDialogPrimitive.Action 为根的界面节点。

### AlertDialogCancel

使用描边按钮样式呈现取消动作并关闭确认对话框。

- 参数 props，构造 AlertDialogCancel 的属性对象。 转交给 AlertDialogPrimitive.Cancel 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 返回值为以 AlertDialogPrimitive.Cancel 为根的界面节点。

## alert.tsx

### Alert

创建带 alert 角色的消息区域，可用 variant 区分错误和常规提示。

- 参数 props，构造 Alert 的属性对象。 转交给 div 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 参数 props.variant，外观变体，控制颜色或布局。
- 返回值为以 div 为根的界面节点。

### AlertTitle

将提示标题放入内容列，并将长标题限制为单行。

- 参数 props，构造 AlertTitle 的属性对象。 转交给 div 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 返回值为以 div 为根的界面节点。

### AlertDescription

在提示框正文列排列说明段落或附加内容。

- 参数 props，构造 AlertDescription 的属性对象。 转交给 div 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 返回值为以 div 为根的界面节点。

## checkbox.tsx

### Checkbox

在 Radix 复选框内显示状态指示器，透传选中状态、禁用属性和变更事件。

- 参数 props，构造 Checkbox 的属性对象。 转交给 CheckboxPrimitive.Root 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 返回值为以 CheckboxPrimitive.Root 为根的界面节点。

## collapsible.tsx

### Collapsible

维护可折叠区域的开合状态，连接触发器及受控内容。

- 参数 props，构造 Collapsible 的属性对象。 转交给 CollapsiblePrimitive.Root 的其余属性，包括该元素支持的事件与可访问性属性。
- 返回值为以 CollapsiblePrimitive.Root 为根的界面节点。

### CollapsibleTrigger

渲染折叠切换控件，激活时由底层组件反转开合状态。

- 参数 props，构造 CollapsibleTrigger 的属性对象。 转交给 CollapsiblePrimitive.CollapsibleTrigger 的其余属性，包括该元素支持的事件与可访问性属性。
- 返回值为以 CollapsiblePrimitive.CollapsibleTrigger 为根的界面节点。

### CollapsibleContent

承载可以随折叠状态显示和隐藏的内容。

- 参数 props，构造 CollapsibleContent 的属性对象。 转交给 CollapsiblePrimitive.CollapsibleContent 的其余属性，包括该元素支持的事件与可访问性属性。
- 返回值为以 CollapsiblePrimitive.CollapsibleContent 为根的界面节点。

## dialog.tsx

### Dialog

建立模态框上下文，为触发器、关闭操作及内容提供同一份开合状态。

- 参数 props，构造 Dialog 的属性对象。 转交给 DialogPrimitive.Root 的其余属性，包括该元素支持的事件与可访问性属性。
- 返回值为以 DialogPrimitive.Root 为根的界面节点。

### DialogTrigger

呈现模态框的打开操作，并将触发元素交给底层控件管理焦点。

- 参数 props，构造 DialogTrigger 的属性对象。 转交给 DialogPrimitive.Trigger 的其余属性，包括该元素支持的事件与可访问性属性。
- 返回值为以 DialogPrimitive.Trigger 为根的界面节点。

### DialogPortal

将模态框子树挂载在独立的 portal 容器中。

- 参数 props，构造 DialogPortal 的属性对象。 转交给 DialogPrimitive.Portal 的其余属性，包括该元素支持的事件与可访问性属性。
- 返回值为以 DialogPrimitive.Portal 为根的界面节点。

### DialogClose

渲染关闭当前模态框的交互元素。

- 参数 props，构造 DialogClose 的属性对象。 转交给 DialogPrimitive.Close 的其余属性，包括该元素支持的事件与可访问性属性。
- 返回值为以 DialogPrimitive.Close 为根的界面节点。

### DialogOverlay

用覆盖视口的遮罩区分背景和当前模态内容，参与开合过渡。

- 参数 props，构造 DialogOverlay 的属性对象。 转交给 DialogPrimitive.Overlay 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 返回值为以 DialogPrimitive.Overlay 为根的界面节点。

### DialogContent

在 portal 中组合遮罩、居中内容及可选的关闭按钮。

- 参数 props，构造 DialogContent 的属性对象。 转交给 DialogPrimitive.Content 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 参数 props.children，放入该组件内容区域的 React 节点。
- 参数 props.showCloseButton，是否在面板内显示内置关闭按钮，默认 true。
- 返回值为以 DialogPortal 为根的界面节点。

### DialogHeader

在模态框上部纵向排列标题和说明，并适配窄屏对齐。

- 参数 props，构造 DialogHeader 的属性对象。 转交给 div 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 返回值为以 div 为根的界面节点。

### DialogFooter

将模态框底部操作在窄屏纵排，宽屏靠末端横排。

- 参数 props，构造 DialogFooter 的属性对象。 转交给 div 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 返回值为以 div 为根的界面节点。

### DialogTitle

提供模态框的可访问名称，并应用标题排版。

- 参数 props，构造 DialogTitle 的属性对象。 转交给 DialogPrimitive.Title 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 返回值为以 DialogPrimitive.Title 为根的界面节点。

### DialogDescription

将补充说明与模态框建立可访问关联。

- 参数 props，构造 DialogDescription 的属性对象。 转交给 DialogPrimitive.Description 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 返回值为以 DialogPrimitive.Description 为根的界面节点。

## label.tsx

### Label

将字段标签关联到可标记的控件，并为禁用状态提供样式。

- 参数 props，构造 Label 的属性对象。 转交给 LabelPrimitive.Root 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 返回值为以 LabelPrimitive.Root 为根的界面节点。

## select.tsx

### Select

建立选择器上下文，关联当前值、触发器与候选项。

- 参数 props，构造 Select 的属性对象。 转交给 SelectPrimitive.Root 的其余属性，包括该元素支持的事件与可访问性属性。
- 返回值为以 SelectPrimitive.Root 为根的界面节点。

### SelectGroup

将相关选项组合为组，可用组标签描述用途。

- 参数 props，构造 SelectGroup 的属性对象。 转交给 SelectPrimitive.Group 的其余属性，包括该元素支持的事件与可访问性属性。
- 返回值为以 SelectPrimitive.Group 为根的界面节点。

### SelectValue

在触发器内展示选中项的显示文本，空值时可显示占位文本。

- 参数 props，构造 SelectValue 的属性对象。 转交给 SelectPrimitive.Value 的其余属性，包括该元素支持的事件与可访问性属性。
- 返回值为以 SelectPrimitive.Value 为根的界面节点。

### SelectTrigger

呈现当前值和展开箭头，允许按尺寸变体控制触发按钮高度。

- 参数 props，构造 SelectTrigger 的属性对象。 转交给 SelectPrimitive.Trigger 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 参数 props.size，尺寸变体，默认 'default'。
- 参数 props.children，放入该组件内容区域的 React 节点。
- 返回值为以 SelectPrimitive.Trigger 为根的界面节点。

### SelectContent

用 portal 定位选项面板，组合可滚动视口及上下滚动按钮。

- 参数 props，构造 SelectContent 的属性对象。 转交给 SelectPrimitive.Content 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 参数 props.children，放入该组件内容区域的 React 节点。
- 参数 props.position，选项浮层使用的定位方式，默认 'popper'。
- 返回值为以 SelectPrimitive.Portal 为根的界面节点。

### SelectLabel

在选项组顶部显示描述文字。

- 参数 props，构造 SelectLabel 的属性对象。 转交给 SelectPrimitive.Label 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 返回值为以 SelectPrimitive.Label 为根的界面节点。

### SelectItem

将选项内容传给 ItemText，并在该值被选中时显示勾选标记。

- 参数 props，构造 SelectItem 的属性对象。 转交给 SelectPrimitive.Item 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 参数 props.children，放入该组件内容区域的 React 节点。
- 返回值为以 SelectPrimitive.Item 为根的界面节点。

### SelectSeparator

在选项或选项组之间插入不可交互的分割线。

- 参数 props，构造 SelectSeparator 的属性对象。 转交给 SelectPrimitive.Separator 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 返回值为以 SelectPrimitive.Separator 为根的界面节点。

### SelectScrollUpButton

为溢出的选项列表提供向上滚动控件。

- 参数 props，构造 SelectScrollUpButton 的属性对象。 转交给 SelectPrimitive.ScrollUpButton 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 返回值为以 SelectPrimitive.ScrollUpButton 为根的界面节点。

### SelectScrollDownButton

为溢出的选项列表提供向下滚动控件。

- 参数 props，构造 SelectScrollDownButton 的属性对象。 转交给 SelectPrimitive.ScrollDownButton 的其余属性，包括该元素支持的事件与可访问性属性。
- 参数 props.className，附加到根元素的样式类，将与组件内置样式合并。
- 返回值为以 SelectPrimitive.ScrollDownButton 为根的界面节点。
