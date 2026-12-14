<template>
  <div class="page-container">
    <div class="page-header">
      <span>角色管理</span>
      <n-button type="primary" v-if="hasPermission('roles.create')" @click="openCreateDialog">新增角色</n-button>
    </div>

    <n-space vertical :size="16">
      <n-card>
        <n-data-table :columns="columns" :data="roles" :loading="loading" />
      </n-card>
    </n-space>

    <n-modal v-model:show="showFormDialog" :title="editingId ? '编辑角色' : '新增角色'" preset="card" style="width: 600px" :mask-closable="false">
      <n-form ref="formRef" :model="form" :rules="formRules" label-placement="left" label-width="90">
        <n-form-item label="角色名称" path="name">
          <n-input v-model:value="form.name" placeholder="请输入角色名称" :maxlength="100" show-count />
        </n-form-item>
        <n-form-item label="角色描述" path="description">
          <n-input
            v-model:value="form.description"
            placeholder="请输入角色描述"
            type="textarea"
            :autosize="{ minRows: 2, maxRows: 4 }"
            :maxlength="500"
            show-count
          />
        </n-form-item>
        <n-form-item label="角色权限" path="permissions">
          <n-checkbox-group v-model:value="form.permissions">
            <n-collapse>
              <n-collapse-item v-for="group in permissionGroups" :key="group.name" :title="`${group.name} (${group.count})`">
                <n-grid :cols="2" :x-gap="16" :y-gap="4">
                  <n-gi v-for="p in group.items" :key="p.code">
                    <n-checkbox :value="p.code">
                      <n-space align="center" :size="4">
                        <span>{{ p.name }}</span>
                        <n-tag :bordered="false" size="tiny" type="default">{{ p.code }}</n-tag>
                      </n-space>
                    </n-checkbox>
                  </n-gi>
                </n-grid>
              </n-collapse-item>
            </n-collapse>
          </n-checkbox-group>
        </n-form-item>
      </n-form>
      <template #footer>
        <n-space justify="end">
          <n-button @click="showFormDialog = false">取消</n-button>
          <n-button type="primary" :loading="submitting" @click="handleSubmit">确认</n-button>
        </n-space>
      </template>
    </n-modal>
  </div>
</template>

<script setup lang="ts">
import { ref, reactive, onMounted, h, computed } from 'vue'
import { useMessage, type FormInst, type FormRules, type DataTableColumns, NButton, NSpace, NTag, NCheckbox, NCheckboxGroup, NGrid, NGi, NCollapse, NCollapseItem } from 'naive-ui'
import { api } from '@/utils/api'
import { resolveCodeMessage } from '@/utils/apiCodes'
import { usePermission } from '@/composables/usePermission'

interface RoleItem {
  id: string
  name: string
  description: string | null
  isSystem: boolean
  permissions: string[]
}

interface PermissionItem {
  code: string
  name: string
  group: string
  description: string
}

const message = useMessage()
const { hasPermission } = usePermission()
const loading = ref(false)
const submitting = ref(false)
const showFormDialog = ref(false)
const formRef = ref<FormInst | null>(null)
const editingId = ref<string | null>(null)

const roles = ref<RoleItem[]>([])
const permissionItems = ref<PermissionItem[]>([])

const permissionGroups = computed(() => {
  const groups: { name: string; items: PermissionItem[]; count: number }[] = []
  const seen = new Set<string>()
  for (const item of permissionItems.value) {
    if (!seen.has(item.group)) {
      seen.add(item.group)
      groups.push({ name: item.group, items: [], count: 0 })
    }
    const group = groups.find(g => g.name === item.group)!
    group.items.push(item)
    group.count++
  }
  return groups
})

const form = reactive({
  name: '',
  description: '',
  permissions: [] as string[]
})

const formRules: FormRules = {
  name: [{ required: true, message: '请输入角色名称', trigger: 'blur' }]
}

const columns: DataTableColumns<RoleItem> = [
  {
    title: '角色名称',
    key: 'name',
    width: 150,
    render(row) {
      return h(
        'div',
        { style: { display: 'flex', alignItems: 'center', gap: '6px' } },
        [
          row.name,
          row.isSystem
            ? h(NTag, { type: 'info', size: 'small', bordered: false }, { default: () => '系统' })
            : null
        ]
      )
    }
  },
  {
    title: '描述',
    key: 'description',
    width: 220,
    ellipsis: { tooltip: true },
    render(row) { return row.description || '-' }
  },
  {
    title: '权限',
    key: 'permissions',
    render(row) {
      if (!row.permissions || row.permissions.length === 0) return '-'
      const maxShow = 4
      const shown = row.permissions.slice(0, maxShow)
      const more = row.permissions.length - maxShow
      return h(NSpace, { size: 4 }, {
        default: () => [
          ...shown.map(p => h(NTag, { size: 'small', bordered: false }, { default: () => p })),
          more > 0 ? h(NTag, { size: 'small', bordered: false }, { default: () => `+${more}` }) : null
        ]
      })
    }
  },
  {
    title: '操作',
    key: 'actions',
    width: 120,
    render(row) {
      if (row.isSystem || !hasPermission('roles.edit')) return '-'
      return h(NSpace, { size: 4 }, {
        default: () => [
          h(NButton, { size: 'small', onClick: () => openEditDialog(row) }, { default: () => '编辑' })
        ]
      })
    }
  }
]

function resetForm() {
  form.name = ''
  form.description = ''
  form.permissions = []
  editingId.value = null
  formRef.value?.restoreValidation()
}

function openCreateDialog() {
  resetForm()
  showFormDialog.value = true
}

function openEditDialog(row: RoleItem) {
  editingId.value = row.id
  form.name = row.name
  form.description = row.description || ''
  form.permissions = [...row.permissions]
  showFormDialog.value = true
}

async function fetchRoles() {
  loading.value = true
  try {
    const res = await api.get<RoleItem[]>('/roles')
    if (res.code === 200 && res.data) {
      roles.value = res.data
    }
  } catch {
    message.error('获取角色列表失败')
  } finally {
    loading.value = false
  }
}

async function fetchPermissions() {
  try {
    const res = await api.get<PermissionItem[]>('/roles/permissions')
    if (res.code === 200 && res.data) {
      permissionItems.value = res.data
    }
  } catch {
    // ignore
  }
}

async function handleSubmit() {
  try {
    await formRef.value?.validate()
  } catch {
    return
  }

  submitting.value = true
  try {
    const payload = {
      name: form.name,
      description: form.description || undefined,
      permissions: form.permissions
    }

    if (editingId.value) {
      const res = await api.put(`/roles/${editingId.value}`, payload)
      if (res.code === 200) {
        message.success('角色更新成功')
        showFormDialog.value = false
        fetchRoles()
      } else {
        message.error(resolveCodeMessage(res.code, res.msg))
      }
    } else {
      const res = await api.post('/roles', payload)
      if (res.code === 200) {
        message.success('创建角色成功')
        showFormDialog.value = false
        fetchRoles()
      } else {
        message.error(resolveCodeMessage(res.code, res.msg))
      }
    }
  } catch {
    message.error('网络错误')
  } finally {
    submitting.value = false
  }
}

onMounted(() => {
  fetchRoles()
  fetchPermissions()
})
</script>
