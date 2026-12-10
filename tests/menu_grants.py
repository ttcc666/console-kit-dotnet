# 同一成员的上传、删除授权分别取自两个角色，验证数据范围与撤权。
import api_contract
from access_management import grant_role, invite
from files_orm import submit
from invites import Browser


def verify_file_operation_roles(url):
    owner = Browser(url)
    owner.owner_session('owner@example.test')
    actor = invite(owner, url, 'actions@example.test')
    base = '/api/t/alpha'
    tree = base + '/menu-tree'
    member = next(row['id'] for row in owner.send(base + '/members')['items'] if row['name'] == 'actions@example.test')
    menu = owner.send(tree + '/new', 'PUT', {
        'kind': 'menu', 'componentKey': 'files', 'routePath': 'team/files', 'label': '团队文件',
        'newActions': [{'key': 'upload'}, {'key': 'delete'}],
    })
    children = {row['actionKey']: row for row in owner.send(tree + '?manage=true')['items'] if row['parentId'] == menu['id']}
    upload = owner.send(base + '/roles', 'POST', {'name': '本人上传', 'nodeIds': [children['upload']['id']], 'dataScope': 'own'})['id']
    delete = owner.send(base + '/roles', 'POST', {'name': '全租户删除', 'nodeIds': [children['delete']['id']], 'dataScope': 'all'})['id']
    grant_role(owner, 'alpha', member, [upload, delete], '')
    inspection = owner.send(base + '/permissions/' + member)
    scopes = inspection['dataScopes']['files']
    assert scopes['upload']['mode'] == 'own' and scopes['delete']['mode'] == 'all', scopes
    assert not scopes['download']['allowed']
    assert {'uploadFile', 'deleteFile', 'listFiles'} <= set(actor.send(tree)['operationIds'])
    assert actor.send(base + '/files')['canUpload']
    files = base + '/files'
    mine = submit(actor, files, 'mine.txt', b'mine')['id']
    shared = submit(owner, files, 'shared.txt', b'shared')['id']
    actor.send(files + '/' + shared + '/download', expected=403)
    role = next(row for row in owner.send(base + '/roles')['items'] if row['id'] == upload)
    assert set(role['nodeIds']) == {menu['id'], children['upload']['id']}
    owner.send(base + '/roles/' + upload, 'PUT', {'name': '本人上传', 'nodeIds': [menu['id']], 'dataScope': 'own'})
    assert not actor.send(base + '/files')['canUpload']
    assert 'uploadFile' not in actor.send(tree)['operationIds']
    assert 'deleteFile' in actor.send(tree)['operationIds']
    submit(actor, files, 'revoked.txt', b'revoked', expected=403)
    actor.send(files + '/' + shared, 'DELETE', expected=204)
    owner.send(base + '/roles/' + delete, 'PUT', {'name': '全租户删除', 'nodeIds': [menu['id']], 'dataScope': 'all'})
    actor.send(files + '/' + mine, 'DELETE', expected=403)
    assert mine in {row['id'] for row in actor.send(files)['items']}


if __name__ == '__main__':
    with api_contract.instance(seed=True) as url:
        verify_file_operation_roles(url)
    print('File operation roles and immediate revocation passed.')
