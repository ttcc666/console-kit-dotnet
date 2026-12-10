// 按上游版本校验固定控件的内容，同时检查业务页面的控件使用方式。
import assert from 'node:assert/strict';
import {createHash} from 'node:crypto';
import {readFile,readdir} from 'node:fs/promises';

// These are checksums of the original files from upstream de00d9aecf83d50a2aba9770fdf25c4811b39281.
const checksums={
  // 用不同视觉样式区分普通和警示反馈。
  'alert':'0e9eab9385e6753abbbe174aa1144a1e474a3982d1940882d6662ab22f3c54a0',
  // 为需要明确确认的操作提供模态提示及确认、取消按钮。
  'alert-dialog':'8e7c789cb1fb385f042359c09c304b04e5dbdc181dab9c3c01ad54f4ac0a5220',
  // 将复选状态呈现为可通过键盘操作的复选框。
  'checkbox':'0428a4df7254b8248d5c7cf240dbe4820fa9014691914acf77f239c66b0429e6',
  // 封装可折叠区域的触发控件和内容区域。
  'collapsible':'9fd25f52e0f6fd1bbfff0f1f3853fecd6a1c7ee1a9118a73f2e59a2ffa411e0a',
  // 组合模态对话框的遮罩、内容、标题与关闭操作。
  'dialog':'4fd152bd6a27516a017d77570e76c5c312ca561ee4a52b3edb37ec076401c02c',
  // 将字段标签与对应表单控件关联。
  'label':'53bb36e761f681d11f3547864e144e29123cf6068892e9aef0af8f67724b4dea',
  // 把选择器的触发按钮、选项列表和选中标志组合为统一控件。
  'select':'fa419a746122fd5439d6ce7bcc99ebddb5534c992bc52901bb01ac0e19f2019d',
};
for(const [file,expected] of Object.entries(checksums)){
  // Normalize Windows checkout line endings before verifying the pinned upstream content.
  const source=(await readFile(new URL(`./src/components/ui/${file}.tsx`,import.meta.url),'utf8')).replaceAll('\r\n','\n');
  assert.equal(createHash('sha256').update(source).digest('hex'),expected,`Unexpected change in vendored ${file}.tsx`);
}
const rawControls=/<(?:button|input|select|option|textarea|label|table|dialog|details|summary)\b/g;
/**
 * 递归检查手写源文件的控件使用，跳过上游 UI 目录并记录违规位置。
 * @param directory - 待递归检查的目录 URL。
 * @returns 目录遍历完成后的 Promise。
 */
async function inspect(directory){
  for(const file of await readdir(directory,{withFileTypes:true})){
    const entry=new URL(file.name+(file.isDirectory()?'/':''),directory);
    if(entry.pathname.endsWith('/src/components/ui/'))continue;
    if(file.isDirectory()){await inspect(entry);continue;}
    if(!/\.[jt]sx$/.test(file.name))continue;
    const source=await readFile(entry,'utf8');
    const found=source.match(rawControls);
    assert.ok(!found,`${file.name} renders direct controls: ${found?.join(', ')}`);
    assert.doesNotMatch(source,/<Input\b(?:\s+[^>]*?)?\btype=['"]checkbox['"]/s,`${file.name} must use the upstream Checkbox, not Input(type=checkbox)`);
  }
}
await inspect(new URL('./src/',import.meta.url));
console.log('PASS: seven upstream files match the pinned shadcn-admin revision; no direct native controls in frontend JSX/TSX outside UI primitives.');
