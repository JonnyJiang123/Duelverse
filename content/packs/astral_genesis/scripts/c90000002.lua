-- 暗影灾厄大魔导 · 维克
local s,id=GetID()
function s.initial_effect(c)
    local e=Effect.CreateEffect(c)
    e:SetCategory(CATEGORY_SPECIAL_SUMMON);e:SetType(EFFECT_TYPE_IGNITION);e:SetRange(LOCATION_HAND|LOCATION_GRAVE)
    e:SetCost(s.cost);e:SetTarget(s.target);e:SetOperation(s.operation);c:RegisterEffect(e)
    local d=Effect.CreateEffect(c)
    d:SetCategory(CATEGORY_DAMAGE);d:SetType(EFFECT_TYPE_SINGLE|EFFECT_TYPE_TRIGGER_F);d:SetCode(EVENT_BATTLE_DESTROYING)
    d:SetCondition(s.damage_condition);d:SetTarget(s.damage_target);d:SetOperation(s.damage_operation);c:RegisterEffect(d)
end
function s.cost(e,tp,eg,ep,ev,re,r,rp,chk)
    if chk==0 then return Duel.IsExistingMatchingCard(Card.IsDiscardable,tp,LOCATION_HAND,0,1,e:GetHandler()) end
    Duel.DiscardHand(tp,Card.IsDiscardable,1,1,REASON_COST|REASON_DISCARD,e:GetHandler())
end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk)
    local c=e:GetHandler()
    if chk==0 then return Duel.GetLocationCount(tp,LOCATION_MZONE)>0 and c:IsCanBeSpecialSummoned(e,0,tp,false,false) end
    Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end
function s.operation(e,tp,eg,ep,ev,re,r,rp)
    local c=e:GetHandler();if c:IsRelateToEffect(e) then Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP) end
end
function s.damage_condition(e,tp,eg,ep,ev,re,r,rp) local target=e:GetHandler():GetBattleTarget(); return target~=nil and target:IsType(TYPE_MONSTER) end
function s.damage_target(e,tp,eg,ep,ev,re,r,rp,chk)
    if chk==0 then return true end;Duel.SetOperationInfo(0,CATEGORY_DAMAGE,nil,0,1-tp,500)
end
function s.damage_operation(e,tp,eg,ep,ev,re,r,rp) Duel.Damage(1-tp,500,REASON_EFFECT) end
