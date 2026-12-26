// Adds a crosshair and tooltip to the charts. The values come from the table under each chart.
for (const chart of document.querySelectorAll('.chart')) {
  const plot = chart.querySelector('.plot');
  const names = [...chart.querySelectorAll('thead th')].slice(1).map(th => th.textContent);
  const holdsValue = chart.dataset.step === 'true';
  const points = [...chart.querySelectorAll('tbody tr')].reverse().map(row => ({
    x: Number(row.dataset.x),
    ys: row.dataset.y.split(' ').map(y => (y === '-' ? null : Number(y))),
    label: row.cells[0].textContent,
    values: [...row.cells].slice(1).map(cell => cell.textContent),
  }));

  const add = (className, parent = plot) => {
    const element = document.createElement('div');
    element.className = className;
    parent.append(element);
    return element;
  };
  const crosshair = add('crosshair');
  const dots = names.map((_, i) => add(`dot line-${i + 1}`));
  const tooltip = add('tooltip');
  let current = points.length - 1;

  const show = index => {
    current = Math.max(0, Math.min(points.length - 1, index));
    const point = points[current];
    crosshair.style.left = `${point.x}%`;
    dots.forEach((dot, i) => {
      dot.hidden = point.ys[i] === null;
      dot.style.left = `${point.x}%`;
      dot.style.top = `${point.ys[i]}%`;
    });

    tooltip.replaceChildren();
    names.forEach((name, i) => {
      const row = add('tooltip-row', tooltip);
      if (names.length > 1) add(`key line-${i + 1}`, row);
      const value = document.createElement('strong');
      value.textContent = point.values[i];
      row.append(value, ` ${name}`);
    });
    add('tooltip-date', tooltip).textContent = point.label;
    tooltip.style.left = `${point.x}%`;
    tooltip.style.transform = `translateX(-${point.x}%)`;
    plot.classList.add('active');
  };

  const nearest = x => {
    let best = 0;
    points.forEach((point, i) => {
      const better = holdsValue
        ? point.x <= x
        : Math.abs(point.x - x) < Math.abs(points[best].x - x);
      if (better) best = i;
    });
    return best;
  };

  const follow = event => {
    const box = plot.getBoundingClientRect();
    show(nearest(((event.clientX - box.left) / box.width) * 100));
  };
  const hide = () => plot.classList.remove('active');

  plot.addEventListener('pointermove', follow);
  plot.addEventListener('pointerdown', follow);
  plot.addEventListener('pointerleave', hide);
  plot.addEventListener('focus', () => { if (plot.matches(':focus-visible')) show(current); });
  plot.addEventListener('blur', hide);
  plot.addEventListener('keydown', event => {
    const target = { ArrowLeft: current - 1, ArrowRight: current + 1, Home: 0, End: points.length - 1 }[event.key];
    if (target === undefined) return;
    event.preventDefault();
    show(target);
  });
}
