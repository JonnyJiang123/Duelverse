-- 暗影学徒法师
local s,id=GetID()
function s.initial_effect(c)
    local e=Effect.CreateEffect(c);e:SetCategory(CATEGORY_DRAW);e:SetType(EFFECT_TYPE_SINGLE|EFFECT_TYPE_TRIGGER_O)
    e:SetCode(EVENT_TO_GRAVE);e:SetProperty(EFFECT_FLAG_DELAY);e:SetTarget(s.target);e:SetOperation(s.operation);c:RegisterEffect(e)
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
    if chk==0 then return Duel.IsPlayerCanDraw(tp,1) end;Duel.SetOperationInfo(0,CATEGORY_DRAW,nil,0,tp,1)
end
function s.operation(e,tp,eg,ep,ev,re,r,rp) Duel.Draw(tp,1,REASON_EFFECT) end
