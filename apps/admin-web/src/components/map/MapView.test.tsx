import { describe, expect, it, vi } from 'vitest';
import { fireEvent, render, screen } from '@testing-library/react';
import { MapView } from './MapView';

const markers = [
  { id: 'game-1', point: { lat: 55.75, lng: 37.61 }, title: 'Волейбол на Патриарших' },
  { id: 'game-2', point: { lat: 55.76, lng: 37.62 }, title: 'Волейбол в Сокольниках' },
];

describe('MapView: маркеры каталога', () => {
  it('показывает несколько маркеров и сообщает о клике', () => {
    const onMarkerClick = vi.fn();
    render(
      <MapView
        center={{ lat: 55.75, lng: 37.61 }}
        markers={markers}
        onMarkerClick={onMarkerClick}
      />,
    );

    const first = screen.getByRole('button', { name: markers[0].title });
    const second = screen.getByRole('button', { name: markers[1].title });
    expect(first).toBeInTheDocument();
    expect(second).toBeInTheDocument();

    fireEvent.click(first);
    expect(onMarkerClick).toHaveBeenCalledWith('game-1', markers[0].point);
  });

  it('без onMarkerClick маркеры не интерактивные', () => {
    render(<MapView center={{ lat: 55.75, lng: 37.61 }} markers={markers} />);
    expect(screen.queryByRole('button', { name: markers[0].title })).not.toBeInTheDocument();
    expect(document.querySelectorAll('.map__marker')).toHaveLength(2);
  });
});
