import { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Layers, Pencil, Plus, RefreshCw, Trash2, Trophy } from 'lucide-react';
import { getErrorMessage } from '@/api/errors';
import { adminApi } from '@/api/endpoints';
import type { SportDto, SportLevelDto, UpsertSportLevelRequest, UpsertSportRequest } from '@/api/types';
import { Badge } from '@/components/ui/Badge';
import { Button } from '@/components/ui/Button';
import { Card, CardBody, CardHeader } from '@/components/ui/Card';
import { ConfirmDialog } from '@/components/ui/ConfirmDialog';
import { DataTable, type Column } from '@/components/ui/DataTable';
import { TextField, ToggleField } from '@/components/ui/Field';
import { Modal } from '@/components/ui/Modal';
import { PageHeader } from '@/components/ui/PageHeader';
import { TableSkeleton } from '@/components/ui/Skeleton';
import { EmptyState, ErrorState } from '@/components/ui/States';
import { useToast } from '@/components/ui/Toast';
import { ru } from '@/i18n';
import { usePageTitle } from '@/hooks/useUi';

interface SportFormState {
  id?: string;
  code: string;
  name: string;
  isActive: boolean;
}

interface LevelFormState {
  id?: string;
  code: string;
  name: string;
  sortOrder: string;
  isActive: boolean;
}

const EMPTY_SPORT: SportFormState = { code: '', name: '', isActive: true };
const EMPTY_LEVEL: LevelFormState = { code: '', name: '', sortOrder: '1', isActive: true };

export function SportsPage() {
  usePageTitle(ru.pages.sports.title);
  const toast = useToast();
  const queryClient = useQueryClient();

  const [selectedSportId, setSelectedSportId] = useState<string | null>(null);
  const [sportModalOpen, setSportModalOpen] = useState(false);
  const [sportForm, setSportForm] = useState<SportFormState>(EMPTY_SPORT);
  const [sportError, setSportError] = useState<string | null>(null);
  const [deleteSport, setDeleteSport] = useState<SportDto | null>(null);

  const [levelModalOpen, setLevelModalOpen] = useState(false);
  const [levelForm, setLevelForm] = useState<LevelFormState>(EMPTY_LEVEL);
  const [levelError, setLevelError] = useState<string | null>(null);
  const [deleteLevel, setDeleteLevel] = useState<SportLevelDto | null>(null);

  const sportsQuery = useQuery({ queryKey: ['admin', 'sports'], queryFn: adminApi.sports.list });
  const levelsQuery = useQuery({
    queryKey: ['admin', 'sports', selectedSportId, 'levels'],
    queryFn: () => adminApi.sports.levels(selectedSportId ?? ''),
    enabled: Boolean(selectedSportId),
  });

  useEffect(() => {
    if (!selectedSportId && sportsQuery.data && sportsQuery.data.length > 0) {
      setSelectedSportId(sportsQuery.data[0]?.id ?? null);
    }
  }, [sportsQuery.data, selectedSportId]);

  const selectedSport = (sportsQuery.data ?? []).find((sport) => sport.id === selectedSportId) ?? null;

  const invalidateSports = async () => {
    await queryClient.invalidateQueries({ queryKey: ['admin', 'sports'] });
  };

  const saveSportMutation = useMutation({
    mutationFn: (form: SportFormState) => {
      const body: UpsertSportRequest = {
        code: form.code.trim().toLowerCase(),
        name: form.name.trim(),
        isActive: form.isActive,
      };
      return form.id ? adminApi.sports.update(form.id, body) : adminApi.sports.create(body);
    },
    onSuccess: async (_result, form) => {
      toast.success(form.id ? ru.pages.sports.sportUpdated : ru.pages.sports.sportCreated);
      setSportModalOpen(false);
      await invalidateSports();
    },
    onError: (error) => setSportError(getErrorMessage(error, ru.errors.unknown)),
  });

  const deleteSportMutation = useMutation({
    mutationFn: (id: string) => adminApi.sports.remove(id),
    onSuccess: async () => {
      toast.success(ru.pages.sports.sportDeleted);
      setDeleteSport(null);
      setSelectedSportId(null);
      await invalidateSports();
    },
    onError: (error) => toast.error(ru.toast.error, getErrorMessage(error)),
  });

  const saveLevelMutation = useMutation({
    mutationFn: (form: LevelFormState) => {
      const body: UpsertSportLevelRequest = {
        code: form.code.trim().toLowerCase(),
        name: form.name.trim(),
        sortOrder: Number(form.sortOrder) || 1,
        isActive: form.isActive,
      };
      if (!selectedSportId) throw new Error('sport is not selected');
      return form.id
        ? adminApi.sports.updateLevel(selectedSportId, form.id, body)
        : adminApi.sports.createLevel(selectedSportId, body);
    },
    onSuccess: async (_result, form) => {
      toast.success(form.id ? ru.pages.sports.levelUpdated : ru.pages.sports.levelCreated);
      setLevelModalOpen(false);
      await invalidateSports();
    },
    onError: (error) => setLevelError(getErrorMessage(error, ru.errors.unknown)),
  });

  const deleteLevelMutation = useMutation({
    mutationFn: (levelId: string) =>
      adminApi.sports.removeLevel(selectedSportId ?? '', levelId),
    onSuccess: async () => {
      toast.success(ru.pages.sports.levelDeleted);
      setDeleteLevel(null);
      await invalidateSports();
    },
    onError: (error) => toast.error(ru.toast.error, getErrorMessage(error)),
  });

  const openCreateSport = () => {
    setSportForm(EMPTY_SPORT);
    setSportError(null);
    setSportModalOpen(true);
  };

  const openEditSport = (sport: SportDto) => {
    setSportForm({ id: sport.id, code: sport.code, name: sport.name, isActive: sport.isActive });
    setSportError(null);
    setSportModalOpen(true);
  };

  const openCreateLevel = () => {
    const maxOrder = Math.max(0, ...(levelsQuery.data ?? []).map((level) => level.sortOrder));
    setLevelForm({ ...EMPTY_LEVEL, sortOrder: String(maxOrder + 1) });
    setLevelError(null);
    setLevelModalOpen(true);
  };

  const openEditLevel = (level: SportLevelDto) => {
    setLevelForm({
      id: level.id,
      code: level.code,
      name: level.name,
      sortOrder: String(level.sortOrder),
      isActive: level.isActive,
    });
    setLevelError(null);
    setLevelModalOpen(true);
  };

  const submitSport = () => {
    if (!sportForm.code.trim()) {
      setSportError(ru.pages.sports.columnCode);
      return;
    }
    if (!sportForm.name.trim()) {
      setSportError(ru.pages.sports.columnName);
      return;
    }
    saveSportMutation.mutate(sportForm);
  };

  const submitLevel = () => {
    if (!levelForm.code.trim()) {
      setLevelError(ru.pages.sports.columnCode);
      return;
    }
    if (!levelForm.name.trim()) {
      setLevelError(ru.pages.sports.columnName);
      return;
    }
    saveLevelMutation.mutate(levelForm);
  };

  const sportColumns: Column<SportDto>[] = [
    {
      key: 'sport',
      header: ru.pages.sports.columnSport,
      sortValue: (sport) => sport.name,
      render: (sport) => (
        <div>
          <div className="table__cell-main">{sport.name}</div>
          <div className="table__cell-sub mono">{sport.code}</div>
        </div>
      ),
    },
    {
      key: 'levels',
      header: ru.pages.sports.columnLevels,
      sortValue: (sport) => sport.levelsCount ?? 0,
      align: 'right',
      render: (sport) => sport.levelsCount ?? 0,
    },
    {
      key: 'active',
      header: ru.pages.sports.columnActive,
      sortValue: (sport) => (sport.isActive ? 1 : 0),
      render: (sport) => (
        <Badge tone={sport.isActive ? 'success' : 'neutral'} dot>
          {sport.isActive ? ru.common.active : ru.common.inactive}
        </Badge>
      ),
    },
    {
      key: 'actions',
      header: '',
      align: 'right',
      render: (sport) => (
        <div className="row" style={{ justifyContent: 'flex-end', gap: 4, flexWrap: 'nowrap' }}>
          <Button
            size="sm"
            variant="ghost"
            icon={<Pencil size={14} />}
            onClick={() => openEditSport(sport)}
            aria-label={`${ru.common.edit}: ${sport.name}`}
          />
          <Button
            size="sm"
            variant="ghost"
            icon={<Trash2 size={14} />}
            onClick={() => setDeleteSport(sport)}
            aria-label={`${ru.common.delete}: ${sport.name}`}
          />
        </div>
      ),
    },
  ];

  const levelColumns: Column<SportLevelDto>[] = [
    {
      key: 'level',
      header: ru.pages.sports.columnName,
      sortValue: (level) => level.sortOrder,
      render: (level) => (
        <div>
          <div className="table__cell-main">{level.name}</div>
          <div className="table__cell-sub mono">{level.code}</div>
        </div>
      ),
    },
    {
      key: 'order',
      header: ru.pages.sports.columnOrder,
      sortValue: (level) => level.sortOrder,
      align: 'right',
      render: (level) => level.sortOrder,
    },
    {
      key: 'active',
      header: ru.pages.sports.columnActive,
      sortValue: (level) => (level.isActive ? 1 : 0),
      render: (level) => (
        <Badge tone={level.isActive ? 'success' : 'neutral'} dot>
          {level.isActive ? ru.common.active : ru.common.inactive}
        </Badge>
      ),
    },
    {
      key: 'actions',
      header: '',
      align: 'right',
      render: (level) => (
        <div className="row" style={{ justifyContent: 'flex-end', gap: 4, flexWrap: 'nowrap' }}>
          <Button
            size="sm"
            variant="ghost"
            icon={<Pencil size={14} />}
            onClick={() => openEditLevel(level)}
            aria-label={`${ru.common.edit}: ${level.name}`}
          />
          <Button
            size="sm"
            variant="ghost"
            icon={<Trash2 size={14} />}
            onClick={() => setDeleteLevel(level)}
            aria-label={`${ru.common.delete}: ${level.name}`}
          />
        </div>
      ),
    },
  ];

  return (
    <div className="stack">
      <PageHeader
        title={ru.pages.sports.title}
        subtitle={ru.pages.sports.subtitle}
        actions={
          <>
            <Button
              variant="secondary"
              icon={<RefreshCw size={16} />}
              onClick={() => void sportsQuery.refetch()}
              loading={sportsQuery.isFetching}
            >
              {ru.common.refresh}
            </Button>
            <Button variant="primary" icon={<Plus size={16} />} onClick={openCreateSport}>
              {ru.pages.sports.addSport}
            </Button>
          </>
        }
      />

      <div className="split-grid">
        <Card>
          <CardHeader
            title={ru.pages.sports.sportsTitle}
            subtitle={sportsQuery.data ? `${ru.common.total}: ${sportsQuery.data.length}` : ru.common.loading}
          />
          <CardBody flush>
            {sportsQuery.isLoading ? (
              <TableSkeleton rows={5} columns={3} />
            ) : sportsQuery.error ? (
              <ErrorState
                error={sportsQuery.error}
                title={ru.pages.sports.loadError}
                onRetry={() => sportsQuery.refetch()}
              />
            ) : (sportsQuery.data ?? []).length === 0 ? (
              <EmptyState
                icon={<Trophy size={24} />}
                title={ru.common.empty}
                text={ru.pages.sports.subtitle}
                action={
                  <Button variant="primary" icon={<Plus size={16} />} onClick={openCreateSport}>
                    {ru.pages.sports.addSport}
                  </Button>
                }
              />
            ) : (
              <DataTable
                columns={sportColumns}
                rows={sportsQuery.data ?? []}
                rowKey={(sport) => sport.id}
                onRowClick={(sport) => setSelectedSportId(sport.id)}
                caption={ru.pages.sports.sportsTitle}
              />
            )}
          </CardBody>
        </Card>

        <Card>
          <CardHeader
            title={ru.pages.sports.levelsTitle}
            subtitle={
              selectedSport
                ? `${ru.pages.sports.levelsFor}: ${selectedSport.name}`
                : ru.pages.sports.selectSport
            }
            actions={
              selectedSport ? (
                <Button size="sm" variant="primary" icon={<Plus size={14} />} onClick={openCreateLevel}>
                  {ru.pages.sports.addLevel}
                </Button>
              ) : null
            }
          />
          <CardBody flush>
            {!selectedSportId ? (
              <EmptyState
                icon={<Layers size={24} />}
                title={ru.pages.sports.selectSport}
                text=""
              />
            ) : levelsQuery.isLoading ? (
              <TableSkeleton rows={4} columns={3} />
            ) : levelsQuery.error ? (
              <ErrorState
                error={levelsQuery.error}
                title={ru.pages.sports.loadError}
                onRetry={() => levelsQuery.refetch()}
              />
            ) : (levelsQuery.data ?? []).length === 0 ? (
              <EmptyState
                icon={<Layers size={24} />}
                title={ru.common.empty}
                text={ru.pages.sports.levelsFor}
                action={
                  <Button variant="primary" icon={<Plus size={16} />} onClick={openCreateLevel}>
                    {ru.pages.sports.addLevel}
                  </Button>
                }
              />
            ) : (
              <DataTable
                columns={levelColumns}
                rows={levelsQuery.data ?? []}
                rowKey={(level) => level.id}
                caption={ru.pages.sports.levelsTitle}
              />
            )}
          </CardBody>
        </Card>
      </div>

      <Modal
        open={sportModalOpen}
        onClose={() => setSportModalOpen(false)}
        title={sportForm.id ? ru.pages.sports.editSport : ru.pages.sports.createSport}
        footer={
          <>
            <Button variant="secondary" onClick={() => setSportModalOpen(false)} disabled={saveSportMutation.isPending}>
              {ru.common.cancel}
            </Button>
            <Button variant="primary" onClick={submitSport} loading={saveSportMutation.isPending}>
              {ru.common.save}
            </Button>
          </>
        }
      >
        <div className="stack">
          {sportError ? <div className="alert alert--danger">{sportError}</div> : null}
          <TextField
            label={ru.pages.sports.columnCode}
            value={sportForm.code}
            onChange={(event) => setSportForm((form) => ({ ...form, code: event.target.value }))}
            hint="volleyball, football, basketball"
            required
          />
          <TextField
            label={ru.pages.sports.columnName}
            value={sportForm.name}
            onChange={(event) => setSportForm((form) => ({ ...form, name: event.target.value }))}
            required
          />
          <ToggleField
            label={ru.common.active}
            checked={sportForm.isActive}
            onChange={(checked) => setSportForm((form) => ({ ...form, isActive: checked }))}
          />
        </div>
      </Modal>

      <Modal
        open={levelModalOpen}
        onClose={() => setLevelModalOpen(false)}
        title={levelForm.id ? ru.pages.sports.editLevel : ru.pages.sports.addLevel}
        subtitle={selectedSport ? `${selectedSport.name}` : undefined}
        footer={
          <>
            <Button variant="secondary" onClick={() => setLevelModalOpen(false)} disabled={saveLevelMutation.isPending}>
              {ru.common.cancel}
            </Button>
            <Button variant="primary" onClick={submitLevel} loading={saveLevelMutation.isPending}>
              {ru.common.save}
            </Button>
          </>
        }
      >
        <div className="stack">
          {levelError ? <div className="alert alert--danger">{levelError}</div> : null}
          <TextField
            label={ru.pages.sports.columnCode}
            value={levelForm.code}
            onChange={(event) => setLevelForm((form) => ({ ...form, code: event.target.value }))}
            hint="beginner, amateur, advanced, pro"
            required
          />
          <TextField
            label={ru.pages.sports.columnName}
            value={levelForm.name}
            onChange={(event) => setLevelForm((form) => ({ ...form, name: event.target.value }))}
            required
          />
          <TextField
            label={ru.pages.sports.columnOrder}
            type="number"
            min={1}
            value={levelForm.sortOrder}
            onChange={(event) => setLevelForm((form) => ({ ...form, sortOrder: event.target.value }))}
          />
          <ToggleField
            label={ru.common.active}
            checked={levelForm.isActive}
            onChange={(checked) => setLevelForm((form) => ({ ...form, isActive: checked }))}
          />
        </div>
      </Modal>

      <ConfirmDialog
        open={Boolean(deleteSport)}
        title={ru.pages.sports.deleteSportTitle}
        description={ru.pages.sports.deleteSportText}
        confirmLabel={ru.common.delete}
        loading={deleteSportMutation.isPending}
        onConfirm={() => deleteSport && deleteSportMutation.mutate(deleteSport.id)}
        onClose={() => setDeleteSport(null)}
      />

      <ConfirmDialog
        open={Boolean(deleteLevel)}
        title={ru.pages.sports.deleteLevelTitle}
        description={ru.pages.sports.deleteLevelText}
        confirmLabel={ru.common.delete}
        loading={deleteLevelMutation.isPending}
        onConfirm={() => deleteLevel && deleteLevelMutation.mutate(deleteLevel.id)}
        onClose={() => setDeleteLevel(null)}
      />
    </div>
  );
}
